import { useEffect, useState } from 'react';
import { Link, useNavigate } from 'react-router';
import { activeProfile } from '../app/active-profile';
import { usePageTitle } from '../app/page-title';
import { getDisplay } from '../app/display';
import { m, useLocale } from '../i18n';
import { spokenFor } from '../profiles/spoken';
import { trip } from '../routing/trip';
import { Turtle } from '../ui/Turtle';
import { Live } from './Live';
import { dropAlerts, takeAlerts } from './ready';
import type { Walk } from './session';
import '../places/places.css';
import '../routing/walk.css';
import './guide.css';

export function Component() {
  const profile = activeProfile();
  const [walk] = useState(trip.walk);
  // A change of needs ends the walk it was planned for.
  if (walk && walk.profile === profile) return <Guided walk={walk} />;
  return (
    <section className="ls-focus">
      <div className="ls-focus-card ls-empty-hero">
        <Turtle size={140} state="idle" />
        <h1>{m.walk_none_yet()}</h1>
        <p>{m.walk_none_yet_body()}</p>
        <Link className="ls-btn ls-btn-primary" to="/?find=1">{m.shell_home_title()}</Link>
      </div>
    </section>
  );
}

function Guided({ walk }: { walk: Walk }) {
  const navigate = useNavigate();
  const locale = useLocale();
  usePageTitle(m.walk_to({ place: walk.to.name }));
  // Directions use recorded clips in English and none in Filipino, until the walker tests a voice.
  const [feedback, say] = useState(() =>
    !spokenFor(getDisplay(), walk.profile.base).voice ? '' : locale === 'fil' ? m.guide_fil_no_voice() : m.guide_clips());
  const [alerts] = useState(() => takeAlerts(say));
  useEffect(() => {
    alerts.listen();
    alerts.unlock();
    return () => dropAlerts(alerts);
  }, [alerts]);
  const end = () => {
    alerts.close();
    delete trip.walk;
    void navigate('/plan');
  };
  const finish = (home: boolean) => {
    alerts.close();
    delete trip.walk;
    trip.places = {};
    if (home) void navigate('/');
  };
  return <Live walk={walk} alerts={alerts} feedback={feedback} say={say} end={end} finish={finish} />;
}
