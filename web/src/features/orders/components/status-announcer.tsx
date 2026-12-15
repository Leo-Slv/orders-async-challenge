import { describeStatusChanges, type TrackedOrder } from '../lib/status';

interface StatusAnnouncerProps {
  changes: readonly TrackedOrder[];
  update: number;
}

/** Must be rendered since the first load: screen readers ignore a region that is born with its message. */
export function StatusAnnouncer({ changes, update }: StatusAnnouncerProps) {
  const message = describeStatusChanges(changes);

  return (
    <div
      role="status"
      aria-live="polite"
      aria-label="Mudanças de status"
      className="sr-only"
    >
      {message && <p key={update}>{message}</p>}
    </div>
  );
}
