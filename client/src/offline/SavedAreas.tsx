/**
 * "Maps you can use without signal": the areas on this phone, and saving another one. The size is worked out from the
 * real data before anything big is fetched.
 */
import { useCallback, useEffect, useId, useMemo, useRef, useState } from 'react';
import { isOnline, useOnline } from '../app/online';
import { m } from '../i18n';
import { formatLongDate } from '../i18n/format';
import { resolveDataSource, type DataSource } from '../map/data-source';
import { useDataSource } from '../map/local-areas';
import { Icon } from '../ui/Icon';
import { Notice, Section } from '../ui/Page';
import { ErrorState, LoadingRows } from '../ui/States';
import { AreaTooBigError, type BBox } from './archive-plan';
import { AREAS_CHANNEL, cameFrom, listAreas, removeArea, type SavedArea } from './areas';
import { startOffline } from './register';
import { NoSpaceError, planArea, saveArea, type AreaChoice, type AreaPlan } from './save-area';
import { progressText, sizeText, underOneMb } from './size';
import './offline.css';

type Problem = 'big' | 'space' | 'failed' | 'signal';
type Stage =
  | { at: 'choose' }
  | { at: 'checking'; choice: AreaChoice }
  | { at: 'confirm'; plan: AreaPlan }
  | { at: 'saving'; plan: AreaPlan; done: number }
  | { at: 'saved'; name: string }
  | { at: 'problem'; kind: Problem; choice: AreaChoice };

const sizeWords = (bytes: number) => (underOneMb(bytes) ? m.offline_size_small() : sizeText(bytes));

function problemOf(error: unknown): Problem {
  if (error instanceof AreaTooBigError) return 'big';
  if (error instanceof NoSpaceError) return 'space';
  return isOnline() ? 'failed' : 'signal';
}

export default function SavedAreas() {
  const online = useOnline();
  const [areas, setAreas] = useState<SavedArea[] | null>(null);
  const source = useDataSource();
  const [stage, setStage] = useState<Stage>({ at: 'choose' });
  const running = useRef<AbortController | null>(null);
  const status = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const read = () => void listAreas().then(setAreas, () => setAreas([]));
    read();
    const channel = new BroadcastChannel(AREAS_CHANNEL);
    channel.onmessage = read;
    return () => {
      channel.close();
      running.current?.abort();
    };
  }, []);

  // Leaving the page would stop the download, so the browser asks first.
  const saving = stage.at === 'saving';
  useEffect(() => {
    if (!saving) return;
    const ask = (event: BeforeUnloadEvent) => event.preventDefault();
    window.addEventListener('beforeunload', ask);
    return () => window.removeEventListener('beforeunload', ask);
  }, [saving]);

  useEffect(() => {
    if (stage.at !== 'choose') status.current?.focus();
  }, [stage.at]);

  const begin = () => {
    running.current?.abort();
    return (running.current = new AbortController());
  };

  const check = useCallback((choice: AreaChoice) => {
    const { signal } = begin();
    setStage({ at: 'checking', choice });
    planArea(choice, signal).then(
      (plan) => !signal.aborted && setStage({ at: 'confirm', plan }),
      (error: unknown) => !signal.aborted && setStage({ at: 'problem', kind: problemOf(error), choice }),
    );
  }, []);

  const save = (plan: AreaPlan) => {
    const { signal } = begin();
    setStage({ at: 'saving', plan, done: 0 });
    // The app's own files come with the first area, also on a phone that saves data.
    startOffline(true);
    saveArea(plan, (done) => !signal.aborted && setStage({ at: 'saving', plan, done }), signal).then(
      () => setStage({ at: 'saved', name: plan.choice.name }),
      (error: unknown) => setStage(signal.aborted ? { at: 'confirm', plan } : { at: 'problem', kind: problemOf(error), choice: plan.choice }),
    );
  };

  const other = () => {
    running.current?.abort();
    setStage({ at: 'choose' });
  };

  if (!('caches' in window)) return <Notice tone="warn" title={m.offline_storage_unsupported()} />;
  return (
    <div className="ls-col">
      <Section title={m.offline_title()} id="areas-saved">
        <Stored areas={areas} source={source} busy={saving} update={check} />
      </Section>
      <Section title={m.offline_new_title()} id="areas-new">
        {stage.at === 'choose' ? (
          <>
            {!online && <Notice tone="warn" title={m.offline_confirm_no_signal()} />}
            <CityList choose={check} />
          </>
        ) : (
          <div className="ls-card ls-card-pad area-step" tabIndex={-1} ref={status} role="group" aria-labelledby="area-step">
            <Step stage={stage} save={save} other={other} check={check} cancel={() => running.current?.abort()} />
          </div>
        )}
      </Section>
    </div>
  );
}

/** One step of saving an area: its size, the download, or what went wrong. */
function Step({ stage, save, other, check, cancel }: {
  stage: Exclude<Stage, { at: 'choose' }>;
  save: (plan: AreaPlan) => void;
  other: () => void;
  check: (choice: AreaChoice) => void;
  cancel: () => void;
}) {
  const another = <button type="button" className="btn btn-secondary" onClick={other}>{m.offline_confirm_other_button()}</button>;
  switch (stage.at) {
    case 'checking':
      return <p id="area-step" role="status">{m.offline_confirm_checking({ placeName: stage.choice.name })}</p>;
    case 'confirm':
      return (
        <>
          <h3 id="area-step">{m.offline_confirm_size({ placeName: stage.plan.choice.name, size: sizeWords(stage.plan.bytes) })}</h3>
          <div className="ls-actions">
            <button type="button" className="btn btn-primary" onClick={() => save(stage.plan)}>
              <Icon name="download" weight="bold" />
              {m.offline_confirm_button()}
            </button>
            {another}
          </div>
        </>
      );
    case 'saving':
      return (
        <>
          <h3 id="area-step">{m.offline_progress({ placeName: stage.plan.choice.name, ...progressText(stage.done, stage.plan.bytes) })}</h3>
          <progress className="area-progress" max={stage.plan.bytes} value={stage.done} aria-labelledby="area-step" />
          <div className="ls-actions">
            <button type="button" className="btn btn-secondary" onClick={cancel}>{m.offline_progress_cancel_button()}</button>
          </div>
        </>
      );
    case 'saved':
      return (
        <>
          <h3 id="area-step" className="area-ready"><Icon name="state-ok" weight="bold" />{m.offline_done({ placeName: stage.name })}</h3>
          <div className="ls-actions">
            <a className="btn btn-primary" href="/">{m.offline_open_map()}</a>
            {another}
          </div>
        </>
      );
    case 'problem':
      return (
        <>
          <h3 id="area-step">{{ big: m.offline_confirm_too_big, space: m.offline_confirm_space, failed: m.offline_confirm_failed, signal: m.offline_confirm_no_signal }[stage.kind]()}</h3>
          <div className="ls-actions">
            {(stage.kind === 'failed' || stage.kind === 'signal') && (
              <button type="button" className="btn btn-primary" onClick={() => check(stage.choice)}>{m.offline_confirm_retry_button()}</button>
            )}
            {another}
          </div>
        </>
      );
  }
}

/** The areas on this phone, with their size and age. */
function Stored({ areas, source, busy, update }: { areas: SavedArea[] | null; source: DataSource | null; busy: boolean; update: (choice: AreaChoice) => void }) {
  const [asking, setAsking] = useState<SavedArea | null>(null);
  if (!areas) return <LoadingRows count={1} />;
  if (!areas.length) return <p className="ls-sub">{m.offline_empty_body()}</p>;
  return (
    <>
      <ul className="ls-card ls-rows">
        {areas.map((area) => {
          const old = !!source?.dataVersion && (source.dataVersion > area.dataVersion || !cameFrom(area, source.root));
          return (
            <li key={area.id} className="area-row">
              <div className="ls-row">
                <span className={old ? 'lead warn' : 'lead ok'} aria-hidden="true"><Icon name="download" variant="tint" /></span>
                <span className="text">
                  <b>{area.name}</b>
                  <span>{sizeWords(area.bytes)}. {old ? m.offline_area_update_note() : m.offline_area_ready()}.</span>
                  <span>{m.offline_area_more_saved({ date: formatLongDate(new Date(area.savedAt)) })}</span>
                </span>
                <span className="end">
                  {old && <button type="button" className="ls-link" disabled={busy} aria-label={`${m.offline_area_update_button()}: ${area.name}`} onClick={() => update(area)}>{m.offline_area_update_button()}</button>}
                  <button type="button" className="ls-link" disabled={busy} aria-label={`${m.offline_area_remove_button()}: ${area.name}`} onClick={() => setAsking(area)}>{m.offline_area_remove_button()}</button>
                </span>
              </div>
            </li>
          );
        })}
      </ul>
      <p className="ls-sub">{m.offline_space_used({ size: sizeWords(areas.reduce((sum, area) => sum + area.bytes, 0)) })}</p>
      {asking && <Remove area={asking} close={() => setAsking(null)} />}
    </>
  );
}

function Remove({ area, close }: { area: SavedArea; close: () => void }) {
  const dialog = useRef<HTMLDialogElement>(null);
  useEffect(() => {
    const el = dialog.current!;
    el.showModal();
    return () => el.close();
  }, []);
  return (
    <dialog ref={dialog} className="area-remove" aria-labelledby="area-remove-title" onCancel={close}>
      <h2 className="ls-section-title" id="area-remove-title">{m.offline_area_remove_confirm_title({ placeName: area.name })}</h2>
      <p>{m.offline_area_remove_confirm_body()}</p>
      <div className="ls-actions">
        <button type="button" className="btn btn-danger" onClick={() => void removeArea(area.id).finally(close)}>{m.offline_area_remove_confirm_button()}</button>
        <button type="button" className="btn btn-secondary" onClick={close}>{m.offline_area_remove_keep_button()}</button>
      </div>
    </dialog>
  );
}

interface City {
  id: string;
  name: string;
  kind: 'region' | 'city';
  bbox: BBox;
}

const plain = (text: string) => text.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase();

async function readCities(): Promise<City[]> {
  const { folder } = await resolveDataSource();
  const res = await fetch(`${folder}/packs/index.json`);
  if (!res.ok) throw new Error('no list');
  const { packs = [] } = (await res.json()) as { packs?: City[] };
  return packs.sort((a, b) => (a.kind === b.kind ? a.name.localeCompare(b.name) : a.kind === 'region' ? 1 : -1));
}

function CityList({ choose }: { choose: (choice: AreaChoice) => void }) {
  const [cities, setCities] = useState<City[] | null | 'error'>(null);
  const [typed, setTyped] = useState('');
  const [attempt, setAttempt] = useState(0);
  const id = useId();
  useEffect(() => {
    let live = true;
    readCities().then((list) => live && setCities(list), () => live && setCities('error'));
    return () => {
      live = false;
    };
  }, [attempt]);
  const shown = useMemo(() => (Array.isArray(cities) ? cities.filter((city) => plain(city.name).includes(plain(typed.trim()))) : []), [cities, typed]);

  if (cities === 'error') return <ErrorState title={m.offline_new_cities_error()} onRetry={() => setAttempt(attempt + 1)} />;
  if (!cities) return <LoadingRows />;
  return (
    <div className="area-cities">
      <label className="form-label" htmlFor={id}>{m.offline_new_city_filter_label()}</label>
      <input id={id} className="form-control" type="search" autoComplete="off" value={typed} onChange={(event) => setTyped(event.target.value)} />
      {shown.length === 0 ? <p className="ls-sub" role="status">{m.offline_new_city_missing()}</p> : (
        <ul className="ls-card ls-rows area-pick" aria-label={m.offline_new_city_tab()}>
          {shown.map((city) => (
            <li key={city.id}>
              <button type="button" className="ls-row" onClick={() => choose({ id: city.id, name: city.name, bbox: city.bbox })}>
                <span className="lead ok" aria-hidden="true"><Icon name="place" variant="tint" /></span>
                <span className="text"><b>{city.name}</b>{city.kind === 'region' && <span>{m.search_kind_region()}</span>}</span>
                <Icon name="chevron-right" className="chev" />
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
