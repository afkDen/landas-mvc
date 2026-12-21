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

  function apply(parts) {
    var theme = parts[0];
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
