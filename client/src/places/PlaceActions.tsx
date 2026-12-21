import { useState } from 'react';
import { Link, useNavigate } from 'react-router';
import { pages } from '../app/nav';
import { m } from '../i18n';
import { trip } from '../routing/trip';
import type { SearchResult } from '../search/engine';
import { Icon } from '../ui/Icon';
import { type ShortcutKind, isAccountPlace, setShortcut, toggleSavedPlace } from './saved-places';
import { useSaved } from './use-saved';

/** The one primary action of a place or station: the walk there. The start stays what it was, else the walker's own spot. */
export function Directions({ to }: { to: SearchResult }) {
  const navigate = useNavigate();
  return (
    <button type="button" className="ls-btn ls-btn-primary find-foot" onClick={() => {
      trip.places = { from: trip.places.from, to };
      delete trip.walk;
      void navigate('/plan');
    }}>
      <Icon name="navigate" weight="bold" />
      {m.find_directions()}
    </button>
  );
}

const SHORTCUTS: Array<[ShortcutKind, string, () => string]> = [['home', 'home', m.shell_saved_home], ['work', 'place', m.shell_saved_work]];

/** Save, Share and Report as three equal tiles. Once a place is saved it can become Home or Work right there. */
export function PlaceActions({ place, path }: { place: SearchResult; path: string }) {
  const { places, shortcuts } = useSaved();
  const [note, setNote] = useState('');
  const isShortcut = SHORTCUTS.some(([kind]) => shortcuts[kind]?.id === place.id);
  const saved = isShortcut || places.some((p) => p.id === place.id);

  const share = async () => {
    const url = new URL(path, window.location.origin).href;
    setNote('');
    try {
      if (navigator.share) return await navigator.share({ title: place.name, url });
      await navigator.clipboard.writeText(url);
      setNote(m.find_share_copied());
    } catch (error) {
      // Closing the phone's share sheet is not a failure.
      if ((error as Error)?.name !== 'AbortError') setNote(m.find_share_failed());
    }
  };
  const save = () => {
    if (isAccountPlace(place.id)) return window.location.assign(pages.saved);
    if (!saved) return void toggleSavedPlace(place);
    for (const [kind] of SHORTCUTS) if (shortcuts[kind]?.id === place.id) setShortcut(kind, null);
    if (places.some((p) => p.id === place.id)) toggleSavedPlace(place);
  };

  return (
    <div className="find-actions ls-cq">
      <div className="ls-actions-tiles">
        <button type="button" className="ls-btn ls-btn-tonal" aria-pressed={saved} onClick={save}>
          <Icon name={saved ? 'saved' : 'save'} variant={saved ? 'duo' : undefined} />
          {saved ? m.find_saved() : m.find_save()}
        </button>
        <button type="button" className="ls-btn ls-btn-tonal" onClick={() => void share()}><Icon name="share" />{m.find_share()}</button>
        <Link className="ls-btn ls-btn-tonal" to={pages.newReport(place, { what: place.name })}><Icon name="report" />{m.find_report()}</Link>
      </div>
      {saved && !isAccountPlace(place.id) && (
        <div className="find-shortcuts" role="group" aria-label={m.find_saved_as()}>
          <span className="ls-sub" aria-hidden="true">{m.find_saved_as()}</span>
          {SHORTCUTS.map(([kind, icon, label]) => {
            const on = shortcuts[kind]?.id === place.id;
            return (
              <button key={kind} type="button" className={on ? 'ls-chip is-on' : 'ls-chip'} aria-pressed={on} onClick={() => setShortcut(kind, on ? null : place)}>
                <Icon name={icon} />
                {label()}
              </button>
            );
          })}
        </div>
      )}
      <p className="ls-sub find-note" role="status">{note}</p>
    </div>
  );
}
