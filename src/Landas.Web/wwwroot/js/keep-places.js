// "Keep the places on this phone?": shows the question only when this phone holds places or needs
// saved before the account, and only until it has been answered once.
(function () {
  var card = document.querySelector('[data-keep-places]');
  if (!card) return;

  var ASKED = 'landas.keep.asked.v1';
  var PLACES = 'landas:plan:saved';
  var SHORTCUTS = 'landas:places:shortcuts.v1';
  var NEEDS = 'landas.profile.active.v1';

  function read(key) {
    try {
      return JSON.parse(localStorage.getItem(key) || 'null');
    } catch (error) {
      return null;
    }
  }

  function markAsked() {
    try {
      localStorage.setItem(ASKED, '1');
    } catch (error) {
      // Storage is blocked, so the question may come back. That is better than losing the answer.
    }
  }

  var places = read(PLACES);
  var shortcuts = read(SHORTCUTS);
  var needs = read(NEEDS);
  var hasPlaces = Array.isArray(places) && places.length > 0;
  var hasShortcuts = !!shortcuts && (!!shortcuts.home || !!shortcuts.work);
  var hasNeeds = !!needs && Array.isArray(needs.saved) && needs.saved.length > 0;

  var asked = false;
  try {
    asked = localStorage.getItem(ASKED) === '1';
  } catch (error) {
    asked = false;
  }
  if (asked || !(hasPlaces || hasShortcuts || hasNeeds)) return;

  card.hidden = false;
  card.querySelector('input[name="Copy"]').value = JSON.stringify({
    places: hasPlaces ? places : [],
    shortcuts: shortcuts || {},
    needs: needs || {}
  });
  card.querySelector('form').addEventListener('submit', markAsked);
  card.querySelector('[data-keep-no]').addEventListener('click', function () {
    markAsked();
    card.hidden = true;
  });
})();
