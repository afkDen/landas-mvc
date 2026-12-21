import { m } from '../i18n/paraglide/messages.js';
import { Turtle } from '../ui/Turtle';

export function LoadingFallback() {
  return (
    <p className="route-state" role="status">
      {m.app_loading()}
    </p>
  );
}

/** Outside the shell (the route itself failed), so it brings its own main landmark. */
export function ErrorPage() {
  return (
    <main className="route-state">
      <Turtle state="thinking" size={140} />
      <h1>{m.app_error_title()}</h1>
      <p>{m.app_error_body()}</p>
      <div className="ls-actions">
        <button type="button" className="ls-btn ls-btn-primary" onClick={() => location.reload()}>
          {m.app_reload_button()}
        </button>
        <a className="ls-btn ls-btn-secondary" href="/">
          {m.app_map_link()}
        </a>
      </div>
    </main>
  );
}
