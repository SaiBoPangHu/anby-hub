// Desktop-side packager for Anby Phone Panel. Run with build.ps1 and JDK 17.
import com.android.apksig.ApkSigner;
import com.android.apksig.ApkVerifier;
import com.android.apksig.KeyConfig;
import com.android.apksig.internal.apk.AndroidBinXmlParser;

import java.io.*;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.nio.charset.StandardCharsets;
import java.nio.file.*;
import java.security.*;
import java.security.cert.X509Certificate;
import java.util.*;
import java.util.zip.*;

public final class BuildPanel {
    private static final String UPSTREAM_SHA256 = "dda08826c86625eff5213d93812aa7274a159c9dd9ee50ccf976eeb94280a888";
    private static final String PACKAGE = "net.oxog.phonebox.deskpanel";
    private static final String MANIFEST = "AndroidManifest.xml";
    private static final String CONTENT = "assets/www/";
    private static final String NOTICE = "assets/A96Desk-LICENSE.txt";
    // These shortened paths in the pinned upstream APK belong solely to the old
    // launcher and tile. Every non-icon resource file still comes from upstream.
    private static final Set<String> OLD_ICONS = Set.of("res/Ki.xml", "res/BW.xml", "res/a7.xml",
            "res/kL.png", "res/Ji.png", "res/HM.png", "res/tg.png", "res/Br.png", "res/J5.png");
    private static final List<String> ICONS = List.of("res/drawable-nodpi-v4/ic_launcher_fg.png", "res/drawable/ic_tile.xml",
            "res/drawable-nodpi-v4/ic_launcher_bg.png", "res/drawable/ic_launcher_mono.xml",
            "res/mipmap-anydpi-v21/ic_launcher.png", "res/mipmap-anydpi-v26/ic_launcher.xml",
            "res/mipmap-anydpi-v33/ic_launcher.xml");
    private record Version(String label, String name, int code) {}
    private static final Version CORE = new Version("PhoneBox", "0.13.4", 89);
    private static final Version PANEL = new Version("\u5b89\u6bd4\u526f\u5c4f\u52a9\u624b", "2.1.1", 21001);

    private static byte[] read(ZipFile zip, String name) throws Exception {
        var entry = Objects.requireNonNull(zip.getEntry(name), "Missing APK entry: " + name);
        try (var in = zip.getInputStream(entry)) { return in.readAllBytes(); }
    }

    private static String sha(byte[] data) throws Exception {
        return HexFormat.of().formatHex(MessageDigest.getInstance("SHA-256").digest(data));
    }

    private static X509Certificate verify(Path file, String label) throws Exception {
        ApkVerifier.Result result = new ApkVerifier.Builder(file.toFile()).build().verify();
        if (!result.isVerified() || !result.isVerifiedUsingV2Scheme() || result.getSignerCertificates().size() != 1)
            throw new SecurityException(label + " failed verification: " + result.getErrors());
        X509Certificate cert = result.getSignerCertificates().get(0);
        System.out.println(label + " signer SHA-256 = " + sha(cert.getEncoded())
                + " | v1=" + result.isVerifiedUsingV1Scheme()
                + " v2=" + result.isVerifiedUsingV2Scheme()
                + " v3=" + result.isVerifiedUsingV3Scheme());
        return cert;
    }

    private static boolean androidBinary(String name) {
        return name.equals("AndroidManifest.xml") || name.equals("classes.dex") || name.equals("resources.arsc")
                || name.startsWith("res/") || name.startsWith("kotlin/") || name.equals("kotlin-tooling-metadata.json")
                || (name.startsWith("META-INF/") && name.endsWith(".version"))
                || name.equals("META-INF/com/android/build/gradle/app-metadata.properties");
    }

    // Only the SHA-pinned upstream AXML is accepted. Its UTF-16 pool shares the
    // application label with PanelTile. Preserve all string indexes, resource
    // IDs and component declarations. Recompute pool offsets and chunk lengths.
    private static byte[] rewriteManifest(byte[] source, Version from, Version to) throws IOException {
        var in = ByteBuffer.wrap(source).order(ByteOrder.LITTLE_ENDIAN);
        int pool = 8, count = in.getInt(pool + 8), table = pool + 28;
        int oldEnd = pool + in.getInt(pool + 4), data = pool + in.getInt(pool + 20);
        if (in.getShort(0) != 3 || in.getShort(2) != pool || in.getInt(4) != source.length
                || in.getShort(pool) != 1 || in.getShort(pool + 2) != 28 || in.getInt(pool + 12) != 0
                || in.getInt(pool + 16) != 0 || in.getInt(pool + 24) != 0 || data != table + count * 4)
            throw new IOException("Expected a plain UTF-16 manifest string pool");
        var out = ByteBuffer.allocate(source.length + (to.label.length() + to.name.length()) * 2 + 4)
                .order(ByteOrder.LITTLE_ENDIAN);
        out.put(source, 0, data);
        int labels = 0, names = 0;
        String[] strings = new String[count];
        for (int i = 0; i < count; i++) {
            int slot = table + i * 4;
            int pos = data + in.getInt(slot);
            int length = in.getShort(pos);
            if (length < 0 || in.getShort(pos + 2 + length * 2) != 0)
                throw new IOException("Unexpected AXML string encoding");
            String text = strings[i] = new String(source, pos + 2, length * 2, StandardCharsets.UTF_16LE);
            if (text.equals(from.label)) { text = to.label; labels++; }
            else if (text.equals(from.name)) { text = to.name; names++; }
            out.putInt(slot, out.position() - data);
            out.putShort((short)text.length()).put(text.getBytes(StandardCharsets.UTF_16LE)).putShort((short)0);
        }
        while ((out.position() & 3) != 0) out.put((byte)0);
        if (labels != 1 || names != 1) throw new IOException("Unexpected version or label in AXML");
        int newEnd = out.position();
        out.putInt(pool + 4, newEnd - pool);
        out.put(source, oldEnd, source.length - oldEnd);
        out.putInt(4, out.position());
        // The integer versionCode has no raw string. Locate it by attribute name.
        int codes = 0;
        for (int pos = oldEnd; pos < source.length; pos += in.getInt(pos + 4)) {
            if (in.getShort(pos) != 0x102 || !strings[in.getInt(pos + 20)].equals("manifest")) continue;
            int start = pos + 16 + in.getShort(pos + 24), stride = in.getShort(pos + 26);
            for (int i = 0; i < in.getShort(pos + 28); i++) {
                int attr = start + i * stride;
                if (!strings[in.getInt(attr + 4)].equals("versionCode")) continue;
                if (in.getInt(attr + 8) != -1 || in.get(attr + 15) != 16 || in.getInt(attr + 16) != from.code)
                    throw new IOException("Unexpected versionCode encoding");
                out.putInt(newEnd - oldEnd + attr + 16, to.code);
                codes++;
            }
        }
        if (codes != 1) throw new IOException("Expected a single versionCode");
        return Arrays.copyOf(out.array(), out.position());
    }

    // Independently parse the signed result using Google's AXML reader, then
    // reverse the three metadata edits and compare every byte with upstream.
    private static void checkManifest(byte[] original, byte[] binary) throws Exception {
        var parser = new AndroidBinXmlParser(ByteBuffer.wrap(binary));
        int packages = 0, names = 0, codes = 0, apps = 0, tiles = 0;
        while (parser.next() != AndroidBinXmlParser.EVENT_END_DOCUMENT) {
            if (parser.getEventType() != AndroidBinXmlParser.EVENT_START_ELEMENT) continue;
            String tag = parser.getName();
            for (int i = 0; i < parser.getAttributeCount(); i++) {
                String name = parser.getAttributeName(i);
                if (tag.equals("manifest")) {
                    if (name.equals("package") && parser.getAttributeStringValue(i).equals(PACKAGE)) packages++;
                    if (name.equals("versionName") && parser.getAttributeStringValue(i).equals(PANEL.name)) names++;
                    if (name.equals("versionCode") && parser.getAttributeIntValue(i) == PANEL.code) codes++;
                }
                if (name.equals("label") && parser.getAttributeValueType(i) == AndroidBinXmlParser.VALUE_TYPE_STRING
                        && parser.getAttributeStringValue(i).equals(PANEL.label)) {
                    if (tag.equals("application")) apps++;
                    if (tag.equals("service")) tiles++;
                }
            }
        }
        if (packages != 1 || names != 1 || codes != 1 || apps != 1 || tiles != 1
                || !Arrays.equals(original, rewriteManifest(binary, PANEL, CORE)))
            throw new IOException("Manifest verification failed");
        System.out.println(PACKAGE + " | " + PANEL.label + " " + PANEL.name + " (" + PANEL.code + ") | core " + CORE.name);
    }

    private static final class Archive extends ZipOutputStream {
        private final ByteArrayOutputStream buffer;
        private final Map<String,String> contents = new TreeMap<>();
        Archive(ByteArrayOutputStream stream) {
            super(stream);
            buffer = stream;
            setLevel(7);
        }
        void file(String name, byte[] bytes, boolean store) throws Exception {
            ZipEntry entry = new ZipEntry(name);
            entry.setTimeLocal(java.time.LocalDateTime.of(2025, 1, 1, 0, 0));
            if (store) {
                entry.setMethod(ZipEntry.STORED);
                entry.setSize(bytes.length);
                CRC32 crc = new CRC32(); crc.update(bytes); entry.setCrc(crc.getValue());
                // Android requires uncompressed resources.arsc on a four-byte boundary.
                int base = buffer.size() + 30 + name.getBytes(StandardCharsets.UTF_8).length;
                if ((base % 4) != 0) {
                    int pad = (4 - ((base + 6) % 4)) % 4;
                    byte[] extra = new byte[6 + pad];
                    extra[0] = 0x35; extra[1] = (byte)0xd9;
                    extra[2] = (byte)(2 + pad); extra[4] = 4;
                    entry.setExtra(extra);
                }
            }
            putNextEntry(entry);
            if (store && (buffer.size() % 4) != 0) throw new IOException("Alignment error: " + name);
            write(bytes); closeEntry(); contents.put(name, sha(bytes));
        }
    }

    private static void validateLayout(Path apk) throws IOException {
        byte[] bytes = Files.readAllBytes(apk);
        var data = java.nio.ByteBuffer.wrap(bytes).order(java.nio.ByteOrder.LITTLE_ENDIAN);
        int end = bytes.length - 22;
        if (data.getInt(end) != 0x06054b50) throw new IOException("Expected standard ZIP layout");
        int count = Short.toUnsignedInt(data.getShort(end + 10));
        int offset = data.getInt(end + 16);
        for (int i = 0; i < count; i++) {
            if (data.getInt(offset) != 0x02014b50) throw new IOException("Malformed central directory");
            int n = Short.toUnsignedInt(data.getShort(offset + 28));
            if (data.getShort(offset + 10) == ZipEntry.STORED) {
                int local = data.getInt(offset + 42);
                int start = local + 30 + Short.toUnsignedInt(data.getShort(local + 26))
                        + Short.toUnsignedInt(data.getShort(local + 28));
                if ((start % 4) != 0) throw new IOException("Unaligned APK entry #" + i);
            }
            offset += 46 + n + Short.toUnsignedInt(data.getShort(offset + 30))
                    + Short.toUnsignedInt(data.getShort(offset + 32));
        }
    }

    public static void main(String[] args) throws Exception {
        Path original = Path.of(args[0]), www = Path.of(args[1]), license = Path.of(args[2]),
                store = Path.of(args[3]), scratch = Path.of(args[4]), target = Path.of(args[5]);
        if (!sha(Files.readAllBytes(original)).equals(UPSTREAM_SHA256))
            throw new SecurityException("Expected PhoneBox 0.13.4 from ersinkoc/phonebox releases");
        var officialCert = verify(original, "PhoneBox upstream");
        String index = Files.readString(www.resolve("index.html"));
        if (!Files.readString(www.resolve("main.js")).contains("./a35.js")
                || !Files.readString(www.resolve("a35.js")).contains("./companion.js")
                || !Files.readString(www.resolve("companion.js")).contains("./companion-art.js")
                || !index.contains("deskClockLevel") || !index.contains("a35.css") || !index.contains("<title>" + PANEL.label))
            throw new IOException("Anby Phone Panel source is not integrated");
        ByteArrayOutputStream buffer = new ByteArrayOutputStream();
        Archive apk = new Archive(buffer);
        try (apk; ZipFile upstream = new ZipFile(original.toFile());
             ZipFile icons = new ZipFile(args[6]); var tree = Files.walk(www)) {
            var entries = upstream.entries();
            while (entries.hasMoreElements()) {
                var e = entries.nextElement();
                if (androidBinary(e.getName()) && !e.isDirectory() && !OLD_ICONS.contains(e.getName())) {
                    byte[] data = read(upstream, e.getName());
                    if (e.getName().equals(MANIFEST)) data = rewriteManifest(data, CORE, PANEL);
                    if (e.getName().equals("resources.arsc")) data = read(icons, e.getName());
                    apk.file(e.getName(), data, e.getMethod() == ZipEntry.STORED);
                }
            }
            for (String icon : ICONS) apk.file(icon, read(icons, icon), icon.endsWith(".png"));
            for (var path : tree.sorted().toList()) {
                if (Files.isSymbolicLink(path)) throw new IOException("Unexpected asset symlink " + path);
                if (!Files.isRegularFile(path)) continue;
                String relative = www.relativize(path).toString().replace('\\', '/');
                if (relative.startsWith(".") || relative.contains("/.") || relative.matches("(?i).*\\.(p12|jks|keystore|key|pem|apk)$"))
                    throw new IOException("Unexpected private asset " + relative);
                var old = upstream.getEntry(CONTENT + relative);
                apk.file(CONTENT + relative, Files.readAllBytes(path), old != null && old.getMethod() == ZipEntry.STORED);
            }
            String note = PANEL.label + " " + PANEL.name + " (Anby Phone Panel). Local UI and manifest edits.\n"
                    + "Compiled Android core: PhoneBox v0.13.4. "
                    + "This package uses a different signing key and is not an official release.\n"
                    + "https://github.com/ersinkoc/phonebox/tree/v0.13.4\n\n" + Files.readString(license);
            apk.file(NOTICE, note.getBytes(StandardCharsets.UTF_8), false);
        }
        for (String required : List.of("AndroidManifest.xml", "classes.dex", "resources.arsc",
                CONTENT + "index.html", CONTENT + "main.js", CONTENT + "a35.js", CONTENT + "a35-usb.js", CONTENT + "a35-ui.js",
                CONTENT + "a35.css", CONTENT + "a35.png", CONTENT + "style.css",
                CONTENT + "companion.js", CONTENT + "companion-art.js"))
            if (!apk.contents.containsKey(required)) throw new IOException("Missing " + required);
        Files.write(scratch, buffer.toByteArray());
        KeyStore ks = KeyStore.getInstance("PKCS12");
        if (args.length != 8) throw new IllegalArgumentException("Expected signing alias");
        String alias = args[7];
        String value = System.getenv("ANBY_STORE_PASSWORD");
        if (value == null || value.isEmpty()) throw new IllegalStateException("Missing keystore password");
        char[] password = value.toCharArray();
        PrivateKey key;
        try (var in = Files.newInputStream(store)) {
            ks.load(in, password);
            key = (PrivateKey)ks.getKey(alias, password);
        } finally { Arrays.fill(password, (char)0); }
        X509Certificate cert = (X509Certificate)ks.getCertificate(alias);
        if (key == null || cert == null || cert.equals(officialCert))
            throw new SecurityException("Choose your own PKCS12 key pair.");
        var signer = new ApkSigner.SignerConfig.Builder("ANBYHUB", new KeyConfig.Jca(key), List.of(cert)).build();
        new ApkSigner.Builder(List.of(signer)).setInputApk(scratch.toFile()).setOutputApk(target.toFile())
                .setV1SigningEnabled(true).setV2SigningEnabled(true).setV3SigningEnabled(true)
                .setV4SigningEnabled(false).build().sign();
        if (!verify(target, "Anby Phone Panel").equals(cert)) throw new SecurityException("Unexpected local signer");
        validateLayout(target);
        try (var signed = new ZipFile(target.toFile()); var upstream = new ZipFile(original.toFile())) {
            checkManifest(read(upstream, MANIFEST), read(signed, MANIFEST));
            for (var entry : Collections.list(upstream.entries())) {
                var name = entry.getName();
                if (entry.isDirectory() || !androidBinary(name) || name.equals(MANIFEST) || name.equals("resources.arsc")) continue;
                if (OLD_ICONS.contains(name)) {
                    if (signed.getEntry(name) != null) throw new IOException("Obsolete icon " + name);
                } else if (!Arrays.equals(read(signed, name), read(upstream, name))) {
                    throw new IOException("Expected original " + name);
                }
            }
            for (var e : apk.contents.entrySet()) {
                if (!sha(read(signed, e.getKey())).equals(e.getValue())) throw new IOException("Mismatch: "+e.getKey());
            }
        }
        System.out.println("Verified " + apk.contents.size() + " entries; original classes.dex = " + apk.contents.get("classes.dex"));
        System.out.println("APK SHA-256 = " + sha(Files.readAllBytes(target)));
    }
}
