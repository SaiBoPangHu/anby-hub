// The route may stay "usb" after an unplug, or become "none" when only ADB
// has restarted. Only the phone's local power and USB broadcasts prove removal.
export function createDeskUsbExit(io) {
  let armed = false, powerOnly = false, generation = 0;
  let prompt = null, timer = 0, deadline = 0;
  const enabled = () => io.active() && io.display().deskUsbExit !== false && io.display().pin !== true;

  function dismiss() {
    clearTimeout(timer);
    if (!prompt) return;
    prompt.remove();
    prompt = null;
    io.restore();
  }
  function reset() {
    ++generation;
    armed = false;
    dismiss();
  }
  function cancel() {
    if (!prompt) return false;
    reset(); // "Continue" lasts until another confirmed USB session.
    return true;
  }
  // Capture both ends of the authenticated report, never a saved layout or
  // an old successful reply that came back after Pause, Back or Continue.
  function onReport(b) {
    const route = io.route();
    if (!enabled() || route === 'wifi') return reset();
    if (route !== 'usb') return;
    const usbPower = b?.usb === null && b.plugged === true && b.source === 'usb';
    if (!usbPower && b?.usb?.connected !== true) return;
    const start = generation;
    return () => {
      if (generation !== start || !enabled() || !io.online() || io.route() !== 'usb') return;
      powerOnly = usbPower;
      armed = true;
    };
  }
  function removed(b) {
    // BatteryManager.EXTRA_PLUGGED is the power source, not charge progress.
    // Missing readings, a full battery and AC power alone cannot trigger exit.
    if (b?.plugged !== false || b.source || !Number.isInteger(b.level) || b.level < 0 || b.level > 100) return false;
    if (b.usb === null) return powerOnly && b.source === '' && !io.online();
    return b.usb?.connected === false && b.usb.configured !== true;
  }
  function show() {
    const sec = io.display().deskUsbExitSec;
    deadline = performance.now() + 1000 * (Number.isInteger(sec) ? Math.max(1, Math.min(15, sec)) : 3);
    io.wake();
    prompt = document.createElement('div');
    prompt.id = 'deskUsbExit';
    prompt.setAttribute('role', 'dialog');
    prompt.setAttribute('aria-modal', 'true');
    prompt.setAttribute('aria-labelledby', 'deskUsbTitle');
    prompt.innerHTML = '<section><h2 id="deskUsbTitle">USB 数据线已拔出</h2>' +
      '<p><strong></strong> 秒后退出副屏，重新插线可取消</p>' +
      '<button type="button">继续使用</button><button type="button">立即退出</button></section>';
    const [stay, exit] = prompt.querySelectorAll('button');
    stay.onclick = cancel;
    exit.onclick = () => check(true);
    document.body.append(prompt);
    stay.focus({preventScroll: true});
  }
  function check(now = false) {
    if (!armed) return;
    if (!enabled() || io.route() === 'wifi') return reset();
    if (!removed(io.battery())) return dismiss();
    if (!prompt || now || performance.now() >= deadline) {
      try { if (!io.canExit()) return reset(); } catch (_) { return reset(); }
      if (!prompt) show();
    }
    const remaining = deadline - performance.now();
    if (now || remaining <= 0) {
      reset();
      io.exit();
      return;
    }
    const label = prompt.querySelector('strong'), seconds = String(Math.ceil(remaining / 1000));
    if (label.textContent !== seconds) label.textContent = seconds;
    // Only the visible countdown runs a fast timer. It keeps working offline.
    timer = setTimeout(check, Math.min(250, Math.ceil(remaining)));
  }
  return {onReport, reset, cancel, tick() { if (!prompt) check(); }};
}
