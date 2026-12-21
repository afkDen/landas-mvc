// Puts the saved look on <html> before the page is drawn. The server already does this for a fresh page; this file
// covers pages opened from the phone's own copy, and tells Bootstrap when "automatic" means dark.
(function () {
  'use strict';
  var root = document.documentElement;
  var dark = window.matchMedia('(prefers-color-scheme: dark)');

  function read() {
    var match = document.cookie.match(/(?:^|; )landas\.display=([^;]*)/);
    var parts = match ? match[1].split('.') : [];
    return parts.length === 4 ? parts : ['auto', 'regular', 'normal', 'on'];
  }

  function set(name, value, usual) {
    if (value === usual) root.removeAttribute(name);
    else root.setAttribute(name, value);
  }

  // Sunset in Manila, to within a minute or two (NOAA solar calculator). The map uses the same rule with its own place.
  function isAfterDark() {
    var now = Date.now();
    var day = 86400000;
    var midnight = Math.floor((now + 8 * 3600000) / day) * day - 8 * 3600000;
    var year = new Date(now).getUTCFullYear();
    var g = (2 * Math.PI / 365.25) * Math.floor((now - Date.UTC(year, 0, 1)) / day);
    var clock = 229.18 * (0.000075 + 0.001868 * Math.cos(g) - 0.032077 * Math.sin(g) -
      0.014615 * Math.cos(2 * g) - 0.040849 * Math.sin(2 * g));
    var tilt = 0.006918 - 0.399912 * Math.cos(g) + 0.070257 * Math.sin(g) -
      0.006758 * Math.cos(2 * g) + 0.000907 * Math.sin(2 * g);
    var lat = 14.5826 * Math.PI / 180;
    var half = 4 * 180 / Math.PI * Math.acos(Math.cos(90.833 * Math.PI / 180) / (Math.cos(lat) * Math.cos(tilt)) -
      Math.tan(lat) * Math.tan(tilt));
    var noon = 1200 - 4 * 120.9787 - clock;
    var minute = (now - midnight) / 60000;
    return minute < noon - half || minute > noon + half;
  }

  // "Automatic" shows the low-glare look after dark, on every page. A walker who switched night on or off on the map
  // keeps that choice until the next sunrise or sunset.
  function isNight() {
    try {
      var choice = (JSON.parse(localStorage.getItem('landas.modes.v1') || '{}') || {}).night;
      if (choice && choice.until > Date.now()) return choice.on;
    } catch (error) {
      /* storage is off: the sun decides */
    }
    return isAfterDark();
  }

  function apply(parts) {
    var theme = parts[0] === 'auto' && isNight() ? 'night' : parts[0];
    root.setAttribute('data-theme', theme);
    set('data-text', parts[1], 'regular');
    set('data-contrast', parts[2], 'normal');
    set('data-motion', parts[3], 'on');
    var isDark = theme === 'dark' || theme === 'night' || (theme === 'auto' && dark.matches);
    root.setAttribute('data-bs-theme', isDark ? 'dark' : 'light');
    share(parts);
  }

  // The map screens keep their own copy of these choices; keep it the same.
  function share(parts) {
    try {
      var key = 'landas.display.v1';
      var saved = JSON.parse(localStorage.getItem(key) || '{}') || {};
      saved.theme = parts[0];
      saved.largerText = parts[1] === 'large';
      saved.doubleText = parts[1] === 'double';
      saved.highContrast = parts[2] === 'high';
      saved.movingPictures = parts[3] !== 'off';
      localStorage.setItem(key, JSON.stringify(saved));
    } catch (error) {
      /* storage is off: the look still applies to this page */
    }
  }

  dark.addEventListener('change', function () { apply(read()); });
  window.landasTheme = { apply: apply };
  apply(read());
})();
