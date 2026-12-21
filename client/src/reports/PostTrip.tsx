import { useEffect, useRef, useState } from 'react';
import { api, ApiError } from '../app/api';
import { pageContext } from '../app/context';
import { m } from '../i18n';
import { cellAt } from '../modes/grid';
import { reportsChanged } from '../modes/store';
import { ASK } from './hazards';
import { pickQuestions, type Candidate, type Fix, type Question } from './post-trip';
import { isHazard } from './rules';
import './report.css';

/** Live reports near the walk: the coarse cells it crossed, never the walk itself. */
async function candidates(track: readonly Fix[]): Promise<Candidate[]> {
  const cells = new Set<string>();
  for (const fix of track) {
    const cell = cellAt(fix.lat, fix.lon);
    if (cell) cells.add(cell.id);
    if (cells.size >= 4) break;
  }
  // The cells are independent: ask for them together, not one after another.
  const lists = await Promise.all(
    [...cells].map(async (id) => {
      const answer = await api<{ reports?: Candidate[] }>('GET', '/api/reports?cell=' + encodeURIComponent(id)).catch(() => null);
      return answer?.reports ?? [];
    }),
  );
  return lists.flat();
}

/** Reports by the walker themself get no question. When the server cannot say, neither does an answer count. */
async function byOthers(question: Question): Promise<boolean> {
  const report = await api<{ yours?: boolean }>('GET', '/api/reports/' + encodeURIComponent(question.id)).catch(() => null);
  return report?.yours === false;
}

/**
 * After arrival: at most two yes/no questions about problems reported on the streets just walked. Asked only
 * when signed in and online; answers carry the one recorded position nearest to the problem, and the server ignores
 * answers from too far away or from the person who reported it.
 */
export function PostTrip({ walked }: { walked: () => readonly Fix[] }) {
  const [questions, setQuestions] = useState<Question[]>([]);
  const [index, setIndex] = useState(0);
  const [busy, setBusy] = useState(false);
  const [thanks, setThanks] = useState(false);
  const [failed, setFailed] = useState(false);
  const snapshot = useRef<Fix[]>([]);

  useEffect(() => {
    snapshot.current = walked().slice();
    if (!pageContext().user || navigator.onLine === false || snapshot.current.length < 2) return;
    let live = true;
    (async () => {
      const picked = pickQuestions(snapshot.current, await candidates(snapshot.current)).filter((q) => isHazard(q.hazard));
      const asked = await Promise.all(picked.map(byOthers));
      if (live) setQuestions(picked.filter((_, i) => asked[i]));
    })().catch(() => undefined);
    return () => {
      live = false;
    };
  }, [walked]);

  if (!questions.length) return null;
  const q = questions[index];

  async function answer(value: 'yes' | 'no' | 'skip') {
    if (!q) return;
    setFailed(false);
    if (value !== 'skip') {
      setBusy(true);
      try {
        await api('POST', '/api/reports/' + encodeURIComponent(q.id) + '/votes', { answer: value, lon: q.at.lon, lat: q.at.lat });
        reportsChanged();
      } catch (error) {
        // A report that is gone needs no answer.
        if (!(error instanceof ApiError) || error.status !== 404) {
          setFailed(true);
          return;
        }
      } finally {
        setBusy(false);
      }
    }
    if (index + 1 < questions.length) setIndex(index + 1);
    else setThanks(true);
  }

  return (
    <section className="rp-ask" aria-labelledby="rp-ask-title">
      <h2 id="rp-ask-title">{m.report_ask_title()}</h2>
      {thanks || !q ? (
        <p role="status">{m.report_ask_thanks()}</p>
      ) : (
        <>
          <p className="rp-ask-question" aria-live="polite">
            {ASK[q.hazard as keyof typeof ASK]()}
          </p>
          <div className="rp-answers">
            <button type="button" className="ls-btn ls-btn-secondary" disabled={busy} onClick={() => void answer('yes')}>
              {m.report_ask_yes()}
            </button>
            <button type="button" className="ls-btn ls-btn-secondary" disabled={busy} onClick={() => void answer('no')}>
              {m.report_ask_no()}
            </button>
            <button type="button" className="ls-link" disabled={busy} onClick={() => void answer('skip')}>
              {m.report_ask_skip()}
            </button>
          </div>
          {failed && <p role="alert">{m.report_ask_failed()}</p>}
          <details className="rp-more" data-disclosure="why">
            <summary>{m.report_ask_why()}</summary>
            <p>{m.report_ask_why_body()}</p>
          </details>
        </>
      )}
    </section>
  );
}
