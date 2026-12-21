// Passkey forms: <form data-passkey="get|create" data-options="...">. The form stays hidden in browsers that cannot
// use passkeys, because the username and password always work.
(() => {
  const supported = window.PublicKeyCredential
    && PublicKeyCredential.parseCreationOptionsFromJSON
    && PublicKeyCredential.parseRequestOptionsFromJSON;
  if (!supported) return;

  // The server said no and told why, for example a wrong password.
  class Refused extends Error {}

  // The browser's own prompt: fingerprint, face or PIN. Throws when the person cancels.
  async function askBrowser(form) {
    const token = form.elements.__RequestVerificationToken.value;
    const body = new URLSearchParams(form.elements.password ? { password: form.elements.password.value } : {});
    const response = await fetch(form.dataset.options, { method: 'POST', headers: { RequestVerificationToken: token }, body });
    if (!response.ok) throw new Refused((await response.json()).detail);
    const options = await response.json();
    return form.dataset.passkey === 'create'
      ? navigator.credentials.create({ publicKey: PublicKeyCredential.parseCreationOptionsFromJSON(options) })
      : navigator.credentials.get({ publicKey: PublicKeyCredential.parseRequestOptionsFromJSON(options) });
  }

  for (const form of document.querySelectorAll('form[data-passkey]')) {
    const button = form.querySelector('button');
    const error = form.querySelector('[data-passkey-error]');
    const usual = error.textContent;
    form.hidden = false;
    form.addEventListener('submit', async (event) => {
      event.preventDefault();
      button.disabled = true;
      error.hidden = true;
      try {
        const credential = await askBrowser(form);
        form.elements.credential.value = JSON.stringify(credential);
        form.submit();
      } catch (problem) {
        error.textContent = (problem instanceof Refused && problem.message) || usual;
        error.hidden = false;
        button.disabled = false;
      }
    });
  }
})();
