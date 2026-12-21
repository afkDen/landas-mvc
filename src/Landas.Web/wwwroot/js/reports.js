// Where the person stands, for a new report ("Use my location") and for an answer to "Is it still there?". The position
// is read only after a tap and goes nowhere but into that form.
(function () {
  'use strict';

  function locate(status, words) {
    status.textContent = words.looking;
    return new Promise(function (resolve, reject) {
      if (!navigator.geolocation) return reject(new Error('no location'));
      navigator.geolocation.getCurrentPosition(resolve, reject, { enableHighAccuracy: true, timeout: 15000, maximumAge: 0 });
    }).then(function (position) {
      status.textContent = words.found || '';
      return position.coords;
    }, function () {
      status.textContent = words.failed;
      return null;
    });
  }

  // The map keeps the reports for ten minutes. After a change of one's own it asks for them again
  // (client/src/modes/store.ts reads this).
  document.addEventListener('submit', function (event) {
    if (event.defaultPrevented || event.target.method !== 'post') return;
    try {
      localStorage.setItem('landas.reports.changed.v1', String(Date.now()));
    } catch (error) {
      // Storage is off, so the map kept nothing either.
    }
  });

  // Six decimals are about 10 cm. The change event tells the map and the form checks.
  function fill(input, degrees) {
    input.value = degrees.toFixed(6);
    input.dispatchEvent(new Event('change', { bubbles: true }));
  }

  // A place filled in by the button or the map takes its error message away.
  document.querySelectorAll('.rp-numbers input').forEach(function (input) {
    input.addEventListener('change', function () {
      if (input.getAttribute('aria-invalid') === 'true') window.jQuery(input).valid();
    });
  });

  // A link from the map names the kind of problem after the "#", beside the spot that the map part reads.
  var kind = new URLSearchParams(location.hash.slice(1)).get('kind');
  if (kind && !document.querySelector('input[name="KindCode"]:checked')) {
    document.querySelectorAll('input[name="KindCode"]').forEach(function (choice) {
      if (choice.value === kind) choice.checked = true;
    });
  }

  var here = document.querySelector('[data-use-location]');
  if (here) {
    here.hidden = false;
    here.addEventListener('click', function () {
      here.disabled = true;
      locate(here.parentElement.querySelector('[data-location-status]'), here.dataset).then(function (spot) {
        here.disabled = false;
        if (!spot) return;
        fill(here.form.elements.Latitude, spot.latitude);
        fill(here.form.elements.Longitude, spot.longitude);
      });
    });
  }

  var answer = document.querySelector('[data-answer-form]');
  if (answer) {
    answer.addEventListener('submit', function (event) {
      if (answer.elements.Latitude.value) return;
      event.preventDefault();
      var button = event.submitter;
      locate(answer.querySelector('[data-location-status]'), answer.dataset).then(function (spot) {
        if (!spot) return;
        fill(answer.elements.Latitude, spot.latitude);
        fill(answer.elements.Longitude, spot.longitude);
        answer.requestSubmit(button);
      });
    });
  }

  // Say a photo is too big before it is uploaded.
  var photo = document.querySelector('input[type="file"][data-max-bytes]');
  if (photo) {
    photo.addEventListener('change', function () {
      var tooLarge = photo.files.length > 0 && photo.files[0].size > Number(photo.dataset.maxBytes);
      photo.setCustomValidity(tooLarge ? photo.dataset.tooLarge : '');
      photo.reportValidity();
    });
  }
})();
