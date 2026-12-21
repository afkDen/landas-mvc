import type { ReactNode } from 'react';
import { Link } from 'react-router';
import { Icon } from './Icon';

/** A group: a title over a card. */
export function Section({ title, id, children, end }: { title: string; id?: string; children: ReactNode; end?: ReactNode }) {
  return (
    <section className="ls-section ls-cq" aria-labelledby={id}>
      <div className="ls-section-head">
        <h2 className="ls-section-title" id={id}>{title}</h2>
        {end}
      </div>
      {children}
    </section>
  );
}

export type Tone = 'neutral' | 'ok' | 'warn' | 'jade';

export interface RowProps {
  icon?: string;
  tone?: Tone;
  title: ReactNode;
  sub?: ReactNode;
  end?: ReactNode;
  /** A link inside the app; shows a chevron. */
  to?: string;
  state?: unknown;
  onClick?: () => void;
}

function RowInner({ icon, tone = 'neutral', title, sub, end, chevron }: RowProps & { chevron?: boolean }) {
  return (
    <>
      {icon && (
        <span className={tone === 'neutral' ? 'lead' : `lead ${tone}`} aria-hidden="true">
          <Icon name={icon} variant="tint" />
        </span>
      )}
      <span className="text">
        <b>{title}</b>
        {sub && <span>{sub}</span>}
      </span>
      {end ?? (chevron ? <Icon name="chevron-right" className="chev" /> : <span />)}
    </>
  );
}

/** A 64 px row: tile, title, one supporting line, trailing value or chevron. A link, a button or plain text. */
export function Row(props: RowProps) {
  if (props.to) return <Link className="ls-row" to={props.to} state={props.state}><RowInner {...props} chevron /></Link>;
  if (props.onClick) return <button type="button" className="ls-row" onClick={props.onClick}><RowInner {...props} chevron /></button>;
  return <div className="ls-row"><RowInner {...props} /></div>;
}

/** A card of rows, as a list for screen readers. */
export function Rows({ rows, label }: { rows: Array<RowProps & { key: string }>; label?: string }) {
  return (
    <div className="ls-card">
      <ul className="ls-rows" aria-label={label}>
        {rows.map(({ key, ...row }) => <li key={key}><Row {...row} /></li>)}
      </ul>
    </div>
  );
}

/** Inset notice: neutral, caution (amber) or problem; icon, bold sentence, one supporting line, optional action. */
export function Notice({ tone = 'neutral', icon, title, children, action }: {
  tone?: 'neutral' | 'warn' | 'problem';
  icon?: string;
  title: ReactNode;
  children?: ReactNode;
  action?: ReactNode;
}) {
  const glyph = icon ?? (tone === 'problem' ? 'state-problem' : tone === 'warn' ? 'state-unknown' : 'info');
  return (
    <div className={tone === 'neutral' ? 'ls-notice' : `ls-notice ${tone}`}>
      <Icon name={glyph} weight="bold" />
      <div>
        <b>{title}</b>
        {children && <p>{children}</p>}
        {action}
      </div>
    </div>
  );
}
