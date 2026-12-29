// ISS (NORAD 25544). No network, GPS, permissions or persistent state.
// Local ES module sgp4.js is satellite.js 6.0.1 (MIT, sgp4-LICENSE.md).
// UTC milliseconds throughout. Azimuth is clockwise from true north.
const DAY = 86400000, MINUTE = 60000, STEP = 30000;
const RAD = Math.PI / 180, MIN_EL = 10, DARK = -6;
const EARTH_KM = 6378.137, AU_KM = 149597870.7;
const jd = time => 2440587.5 + time / DAY;
const monotonic = () => performance.now();
const pause = () => new Promise(resolve => setTimeout(resolve, 0));
function fail(code, message) {
  throw Object.assign(new Error(message), {code});
}

// TLE fields are fixed-width. A minus contributes one to the checksum.
// https://celestrak.org/columns/v04n03/
function tleLine(input, n) {
  const s = typeof input === 'string' ? input.trim() : '';
  if (s.length !== 69 || !s.startsWith(n + ' 25544') || !/^[ 0-9A-Z.+-]+$/.test(s))
    fail('INVALID_TLE', '轨道数据格式错误或卫星编号不符');
  let sum = 0;
  for (let i = 0; i < 68; i++) {
    const digit = s.charCodeAt(i) - 48;
    if (digit >= 0 && digit <= 9) sum += digit;
    else if (s[i] === '-') sum++;
  }
  if (String(sum % 10) !== s[68]) fail('INVALID_TLE', '轨道数据校验失败，请重新获取');
  return s;
}
function elements(first, second) {
  const a = tleLine(first, 1), b = tleLine(second, 2);
  if (!/^\d{5}\.\d{8}$/.test(a.slice(18, 32)) ||
      !/^[ +\-]\.\d{8}$/.test(a.slice(33, 43)) ||
      ![a.slice(44, 52), a.slice(53, 61)].every(s => /^[ +\-]\d{5}[+\-]\d$/.test(s)) ||
      ![8, 17, 34, 43].every(i => /^ *\d{1,3}\.\d{4}$/.test(b.slice(i, i + 8))) ||
      !/^\d{7}$/.test(b.slice(26, 33)) || !/^ *\d{1,2}\.\d{8}$/.test(b.slice(52, 63)))
    fail('INVALID_TLE', '轨道根数字段缺失或格式不正确');
  const yy = +a.slice(18, 20), year = yy < 57 ? 2000 + yy : 1900 + yy;
  const day = +a.slice(20, 32), jan = Date.UTC(year, 0, 1);
  const motion = +b.slice(52, 63);
  if (day < 1 || day >= 1 + (Date.UTC(year + 1, 0, 1) - jan) / DAY ||
      +b.slice(8, 16) > 180 || [17, 34, 43].some(i => +b.slice(i, i + 8) >= 360) ||
      motion < 14 || motion > 17) fail('INVALID_TLE', '轨道历元或空间站轨道参数超出范围');
  return {a, b, epoch:Math.round(jan + (day - 1) * DAY)};
}

// Approximate equatorial Sun vector of date, in km. Keep angles in degrees
// until the trig calls. https://aa.usno.navy.mil/faq/sun_approx
function sunVector(julian) {
  const d = julian - 2451545;
  const g = (357.529 + .98560028 * d) * RAD;
  const l = (280.459 + .98564736 * d + 1.915 * Math.sin(g) + .020 * Math.sin(2 * g)) * RAD;
  const e = (23.439 - .00000036 * d) * RAD;
  const r = AU_KM * (1.00014 - .01671 * Math.cos(g) - .00014 * Math.cos(2 * g));
  return {x:r * Math.cos(l), y:r * Math.sin(l) * Math.cos(e), z:r * Math.sin(l) * Math.sin(e)};
}

// Does the ray from the satellite towards the Sun's centre miss Earth?
// A spherical limb and a point Sun approximate the partial shadow boundary.
function sunlit(p, sun) {
  const x = sun.x - p.x, y = sun.y - p.y, z = sun.z - p.z;
  const dot = p.x * x + p.y * y + p.z * z;
  if (dot >= 0) return true;
  const r2 = p.x * p.x + p.y * p.y + p.z * p.z;
  return r2 - dot * dot / (x * x + y * y + z * z) > EARTH_KM * EARTH_KM;
}

// Subsecond numerical refinement is for smooth boundaries. Real orbital
// uncertainty and the approximate shadow model are larger than this.
function crossing(lo, hi, test, rising) {
  while (hi - lo > 50) {
    const mid = Math.floor((lo + hi) / 2);
    if (test(mid) === rising) hi = mid;
    else lo = mid;
  }
  return rising ? hi : lo;
}
function maximum(lo, hi, elevation) {
  while (hi - lo > 40) {
    const delta = Math.floor((hi - lo) / 3);
    if (elevation(lo + delta) < elevation(hi - delta)) lo += delta;
    else hi -= delta;
  }
  return Math.round((lo + hi) / 2);
}

/**
 * Future 72 h (including an ongoing pass), stopping at epoch + 7 days.
 * A pass runs between the two 10-degree crossings. visible* refers only
 * to the sunlit interval with local solar altitude <= -6 degrees. These
 * are opportunities, not predictions of brightness, clouds or obstructions.
 * The time of the geometric peak can lie outside the viewing interval.
 */
export async function predict({line1, line2, lat, lon, now = Date.now()} = {}) {
  if (!Number.isFinite(lat) || Math.abs(lat) > 90 || !Number.isFinite(lon) || Math.abs(lon) > 180)
    fail('INVALID_SITE', '观测地点经纬度不正确');
  if (!Number.isSafeInteger(now)) fail('INVALID_TIME', '请检查手机日期和时间');
  const {a, b, epoch} = elements(line1, line2);
  const expires = epoch + 7 * DAY;
  if (now >= expires) fail('EXPIRED', '空间站轨道数据已过期，请更新');
  if (now < epoch - DAY) fail('INVALID_TIME', '轨道历元晚于当前日期，请检查手机时间');
  const until = Math.min(now + 3 * DAY, expires);
  const {twoline2satrec, sgp4, gstime, eciToEcf, ecfToLookAngles} = await import('./sgp4.js');
  const sat = twoline2satrec(a, b);
  if (sat.error || !Number.isFinite(sat.jdsatepoch)) fail('INVALID_TLE', '空间站轨道根数不可用');
  const observer = {latitude:lat * RAD, longitude:lon * RAD, height:0};
  const position = time => {
    const point = sgp4(sat, (time - epoch) / MINUTE)?.position;
    if (!point || !Number.isFinite(point.x + point.y + point.z))
      fail('PROPAGATION', '轨道推算失败，请更新轨道数据');
    return point;
  };
  const look = time => ecfToLookAngles(observer, eciToEcf(position(time), gstime(jd(time))));
  const elevation = time => look(time).elevation / RAD;
  const azimuth = time => (look(time).azimuth / RAD + 360) % 360;
  const above = time => elevation(time) >= MIN_EL;
  const viewable = time => {
    const julian = jd(time), sun = sunVector(julian);
    const solarEl = ecfToLookAngles(observer, eciToEcf(sun, gstime(julian))).elevation / RAD;
    return solarEl <= DARK && sunlit(position(time), sun);
  };
  // Deliberately use short async slices, including during illumination search.
  // This also works when WebView cannot intercept module worker requests.
  let slice = monotonic();
  const yieldScreen = async () => { await pause(); slice = monotonic(); };
  async function viewWindow(start, end) {
    let first = viewable(start) ? start : null;
    for (let t = start; t < end;) {
      const next = Math.min(end, t + 1000);
      const yes = viewable(next);
      if (yes && first === null) first = crossing(t, next, viewable, true);
      if (!yes && first !== null) return [first, crossing(t, next, viewable, false)];
      t = next;
      if (monotonic() - slice >= 5) await yieldScreen();
    }
    return first === null ? [null, null] : [first, end];
  }

  const passes = [], pad = 12 * MINUTE;
  // Bracket maxima rather than scanning for samples above 10 degrees. This
  // preserves short grazing passes whose highest point falls between samples.
  let t = now - pad, left = elevation(t - STEP), centre = elevation(t);
  for (; t <= until + pad; t += STEP) {
    const right = elevation(t + STEP);
    if (centre > 3 && centre >= left && centre > right) {
      const peak = maximum(t - STEP, t + STEP, elevation);
      const maxEl = elevation(peak);
      if (maxEl >= MIN_EL) {
        const start = crossing(peak - pad, peak, above, true);
        const end = crossing(peak, peak + pad, above, false);
        if (end > now && start < until && end <= expires && end > start) {
          const [visibleStart, visibleEnd] = await viewWindow(start, end);
          const visible = visibleStart !== null && visibleEnd > visibleStart;
          const visiblePeak = visible ? Math.min(visibleEnd, Math.max(visibleStart, peak)) : null;
          passes.push({
            start, peak, end, maxEl, azStart:azimuth(start), azEnd:azimuth(end),
            visible, visibleStart:visible ? visibleStart : null, visibleEnd:visible ? visibleEnd : null,
            visiblePeak, visibleMaxEl:visible ? elevation(visiblePeak) : null,
            visibleAzStart:visible ? azimuth(visibleStart) : null,
            visibleAzEnd:visible ? azimuth(visibleEnd) : null
          });
        }
      }
    }
    left = centre;
    centre = right;
    if (monotonic() - slice >= 5) await yieldScreen();
  }
  return {epoch, expires, until, passes};
}
