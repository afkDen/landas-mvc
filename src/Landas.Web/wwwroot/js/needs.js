// Your needs without an account: the chosen ready-made set is kept on this phone, where the map reads it.
(function () {
  'use strict';
  var KEY = 'landas.profile.active.v1';
  var list = document.querySelector('[data-needs-here]');
  if (!list) return;
  var tiles = Array.from(list.querySelectorAll('[data-needs]'));

  function read() {
    try {
      return JSON.parse(localStorage.getItem(KEY) || 'null') || {};
    } catch (error) {
      return {};
    }
  }

  function show(id) {
    tiles.forEach(function (tile) {
      var on = tile.dataset.needs === id;
      tile.setAttribute('aria-pressed', String(on));
      tile.querySelector('[data-on]').hidden = !on;
      tile.querySelector('[data-off]').hidden = on;
    });
    document.querySelectorAll('[data-needs-limits]').forEach(function (limits) {
      limits.hidden = limits.dataset.needsLimits !== id;
    });
  }

  tiles.forEach(function (tile) {
    tile.disabled = false;
    tile.addEventListener('click', function () {
      var kept = read();
      try {
        localStorage.setItem(KEY, JSON.stringify({ id: tile.dataset.needs, saved: Array.isArray(kept.saved) ? kept.saved : [] }));
      } catch (error) {
        document.querySelector('[data-needs-blocked]').hidden = false;
        return;
      }
      if (list.dataset.back) location.assign(list.dataset.back);
      else show(tile.dataset.needs);
    });
  });

  var known = tiles.some(function (tile) { return tile.dataset.needs === read().id; });
  show(known ? read().id : 'standard');
})();
