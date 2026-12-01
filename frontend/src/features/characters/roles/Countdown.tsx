import { remainingLabel, remainingShare } from './roles';
import styles from './Roles.module.css';

/** A clock ring that empties as the campaign clock moves (each Round of a fight is 3 seconds). */
export function Countdown({ startedAt, expiresAt, now, size = 34 }: { startedAt: number; expiresAt: number; now: number; size?: number }) {
  const share = remainingShare(startedAt, expiresAt, now);
  const r = size / 2 - 3;
  const length = 2 * Math.PI * r;
  const left = expiresAt - now;
  return (
    <svg className={styles.ring} width={size} height={size} viewBox={`0 0 ${size} ${size}`} role="img" aria-label={remainingLabel(left)}>
      <title>{remainingLabel(left)}</title>
      <circle className={styles.ringTrack} cx={size / 2} cy={size / 2} r={r} strokeWidth={3} />
      <circle className={`${styles.ringFill} ${share < 0.2 ? styles.ringLow : ''}`} cx={size / 2} cy={size / 2} r={r} strokeWidth={3}
        strokeDasharray={length} strokeDashoffset={length * (1 - share)} transform={`rotate(-90 ${size / 2} ${size / 2})`} strokeLinecap="round" />
      <text x="50%" y="54%" textAnchor="middle" dominantBaseline="middle" fontSize={size / 4} fill="currentColor">{remainingLabel(left).split(' ')[0]}</text>
    </svg>
  );
}
