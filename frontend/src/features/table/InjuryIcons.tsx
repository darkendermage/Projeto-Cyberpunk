import type { ReactNode } from 'react';
import { tv } from '../../i18n';
import { groupInjuries, type InjuryIcon } from './board/injuryIcons';
import styles from './Table.module.css';

// The board's pictograms (board/injuryIcons.ts) as SVG, on a -10..10 box.
const STROKE = { fill: 'none', stroke: 'currentColor', strokeWidth: 1.8, strokeLinecap: 'round', strokeLinejoin: 'round' } as const;

const ICON: Record<InjuryIcon, ReactNode> = {
  leg: <polyline points="-1.2,-6.2 -0.6,2.5 3.7,4.3" {...STROKE} />,
  arm: <polyline points="-6.2,-1.2 0,1.9 5,-3.7" {...STROKE} />,
  hand: (
    <>
      <path d="M-3.1 0V-5M-1 0V-5M1 0V-5M3.1 0V-5" {...STROKE} />
      <rect x="-4" y="-0.3" width="8" height="5.3" rx="1.9" fill="currentColor" />
    </>
  ),
  eye: (
    <>
      <ellipse rx="6.2" ry="3.4" {...STROKE} />
      <circle r="1.7" fill="currentColor" />
    </>
  ),
  ear: <path d="M-3.5 -2.5A4.3 4.3 0 1 1 -1 4M-1.5 -0.5A1.9 1.9 0 1 1 0.8 1.5" {...STROKE} />,
  head: (
    <>
      <circle cy="-0.9" r="4.3" {...STROKE} />
      <polyline points="-0.9,-4.6 0.6,-1.9 -0.3,0.6" {...STROKE} strokeWidth={1.2} />
    </>
  ),
  torso: <path d="M-4.6 -3.1Q0 -4.6 4.6 -3.1M-4.6 0Q0 -1.5 4.6 0M-4.6 3.1Q0 1.6 4.6 3.1M0 -6.2V6.2" {...STROKE} />,
  lung: (
    <>
      <ellipse cx="-2.6" cy="0.6" rx="2.2" ry="4.3" {...STROKE} />
      <ellipse cx="2.6" cy="0.6" rx="2.2" ry="4.3" {...STROKE} />
      <path d="M0 -6.2V-1.9" {...STROKE} />
    </>
  ),
  spine: (
    <>
      {[-4.6, -1.5, 1.5, 4.6].map((y) => <rect key={y} x="-1.9" y={y - 1.1} width="3.7" height="2.2" rx="0.6" fill="currentColor" />)}
    </>
  ),
  foreign: (
    <>
      <path d="M-6.2 6.2L3.7 -3.7" {...STROKE} />
      <polygon points="5.9,-5.9 1.5,-4.3 4.3,-1.5" fill="currentColor" />
    </>
  ),
  burn: <polygon points="0,-6.2 3.7,0.6 1.9,6.2 -1.9,6.2 -3.7,0.6" fill="currentColor" />,
  generic: (
    <>
      <path d="M0 -6.2V1.5" {...STROKE} />
      <circle cy="4.6" r="1" fill="currentColor" />
    </>
  ),
};

/** Critical Injuries as icons: one per kind, the count when taken more than once, the name on hover. */
export function InjuryIcons({ injuries }: { injuries: readonly string[] }) {
  if (injuries.length === 0) return null;
  return (
    <span className={styles.injuryIcons}>
      {groupInjuries(injuries).map((g) => {
        const label = tv(g.name) + (g.count > 1 ? ` ×${g.count}` : '');
        return (
          <span key={g.name} className={styles.injuryIcon} title={label} role="img" aria-label={label}>
            <svg viewBox="-10 -10 20 20" aria-hidden><circle r="9.5" className={styles.injuryIconBack} />{ICON[g.icon]}</svg>
            {g.count > 1 && <span className={styles.injuryIconCount}>{g.count}</span>}
          </span>
        );
      })}
    </span>
  );
}
