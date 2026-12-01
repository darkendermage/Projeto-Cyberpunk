import { useMemo, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { problemMessage } from '../../api/characters';
import { marketApi, marketKeys } from '../../api/nightMarket';
import { tableApi, tableKeys } from '../../api/table';
import type { PlayerMarket, PlayerMarketListing, TableMarketState } from '../../api/tableTypes';
import type { HaggleResult } from '../../api/nightMarketTypes';
import { Badge, Button, NumberInput, Select, Spinner } from '../../components/ui/ui';
import { formatEb } from '../../lib/format';
import { useToast } from '../../state/ToastContext';
import { t, tv } from '../../i18n';
import { CONDITION_LABEL, qualityLabel } from '../night-market/nightMarket';
import { groupByStall, matchesListing } from './market';
import styles from './TableMarket.module.css';

/** GM: pick one of the generated markets and open it to the players (they see it in their Market tab). */
export function GmMarketTab() {
  const client = useQueryClient();
  const toast = useToast();
  const markets = useQuery({ queryKey: marketKeys.list, queryFn: marketApi.list });
  const shared = useQuery({ queryKey: tableKeys.market, queryFn: tableApi.market });
  const [picked, setPicked] = useState<number | null>(null);
  const [busy, setBusy] = useState(false);
  const choice = picked ?? shared.data?.marketId ?? markets.data?.[0]?.id ?? null;

  const share = async (marketId: number | null) => {
    setBusy(true);
    try {
      client.setQueryData<TableMarketState>(tableKeys.market, await tableApi.shareMarket(marketId));
    } catch (e) {
      toast.notify(problemMessage(e), 'error');
    } finally {
      setBusy(false);
    }
  };

  if (markets.isLoading || shared.isLoading) return <Spinner />;
  const open = shared.data?.marketId ?? null;
  return (
    <div className={styles.gm}>
      <p className={styles.muted}>
        {t('Escolha um Night Market gerado e abra para os jogadores: eles veem as bancas na aba Mercado e compram com o dinheiro da própria ficha (o preço pedido, sem pechincha; a pechincha continua com você na página do mercado).',
          'Pick a generated Night Market and open it to the players: they see the stalls in their Market tab and buy with their own sheet’s money (the asking price, no haggling; haggling stays with you on the market page).')}
      </p>
      {open != null && (
        <div className={styles.openBox}>
          <Badge tone="cyan">{t('Aberto', 'Open')}</Badge> <b>{shared.data?.name}</b>
          <div className={styles.row}>
            <a className={styles.link} href={`/night-market/${open}`} target="_blank" rel="noreferrer">{t('Gerenciar (vendas, pechincha, eventos)', 'Manage (sales, haggling, events)')}</a>
            <Button variant="ghost" disabled={busy} onClick={() => void share(null)}>{t('Fechar para os jogadores', 'Close for the players')}</Button>
          </div>
        </div>
      )}
      {(markets.data ?? []).length === 0 ? (
        <p className={styles.muted}>
          {t('Nenhum mercado gerado ainda. ', 'No market generated yet. ')}
          <a className={styles.link} href="/night-market" target="_blank" rel="noreferrer">{t('Gerar um Night Market', 'Generate a Night Market')}</a>
        </p>
      ) : (
        <div className={styles.row}>
          <Select aria-label={t('Mercado', 'Market')} value={choice ?? ''} onChange={(e) => setPicked(Number(e.target.value))}>
            {(markets.data ?? []).map((m) => (
              <option key={m.id} value={m.id}>{m.name} · {m.listings} {t('itens', 'items')}{m.status === 'Closed' ? t(' (encerrado)', ' (closed)') : ''}</option>
            ))}
          </Select>
          <Button variant="primary" disabled={busy || choice == null || choice === open} onClick={() => choice != null && void share(choice)}>
            {open == null ? t('Abrir para os jogadores', 'Open to the players') : t('Trocar mercado', 'Switch market')}
          </Button>
          <a className={styles.link} href="/night-market" target="_blank" rel="noreferrer">{t('Gerar novo', 'Generate new')}</a>
        </div>
      )}
    </div>
  );
}

/** Player: the market the GM opened, by stall, with a buy button that charges the seat's sheet. */
export function PlayerMarketTab({ market, canBuy, onBuy, onHaggle }: {
  market: PlayerMarket | null;
  canBuy: boolean;
  onBuy: (listing: PlayerMarketListing, quantity: number, haggle?: { buyerRolls: number[]; sellerRolls: number[]; dealId: string | null }) => Promise<void>;
  /** A Fixer haggles first (CP:R p.160-161): the buy then repeats those dice with the deal picked. */
  onHaggle?: (listing: PlayerMarketListing) => Promise<HaggleResult>;
}) {
  const [haggles, setHaggles] = useState<Record<number, HaggleResult>>({});
  const [deals, setDeals] = useState<Record<number, string>>({});
  const [q, setQ] = useState('');
  const [buying, setBuying] = useState<number | null>(null);
  const [qty, setQty] = useState<Record<number, number>>({});
  const groups = useMemo(() => (market ? groupByStall(market, market.listings.filter((l) => matchesListing(l, q))) : []), [market, q]);

  if (!market) return <p className={styles.muted}>{t('O mestre não abriu nenhum Night Market.', 'The GM hasn’t opened a Night Market.')}</p>;
  const buy = async (l: PlayerMarketListing) => {
    setBuying(l.id);
    try {
      const h = haggles[l.id];
      await onBuy(l, qty[l.id] ?? 1, h?.success ? { buyerRolls: h.buyerRolls, sellerRolls: h.sellerRolls, dealId: deals[l.id] ?? null } : undefined);
      setHaggles((o) => { const n = { ...o }; delete n[l.id]; return n; });
    } finally {
      setBuying(null);
    }
  };
  return (
    <div className={styles.player}>
      <div>
        <b>{market.name}</b>
        <div className={styles.muted}>{tv(market.preset)} · {t('Organização', 'Run by')}: {market.organizer}</div>
        {!market.open && <Badge tone="amber">{t('Encerrado: sem vendas agora', 'Closed: no sales right now')}</Badge>}
      </div>
      <input className={styles.search} type="search" value={q} onChange={(e) => setQ(e.target.value)} placeholder={t('Procurar item', 'Search items')} />
      {groups.length === 0 && <p className={styles.muted}>{t('Nada encontrado.', 'Nothing found.')}</p>}
      {groups.map((g) => (
        <section key={g.code} className={styles.stall}>
          <h4 className={styles.stallTitle}>{tv(g.label)}</h4>
          {g.listings.map((l) => {
            const quality = qualityLabel(l.quality);
            return (
              <div key={l.id} className={styles.listing}>
                <div className={styles.listingMain}>
                  <span className={styles.name} title={l.description ? tv(l.description) : undefined}>{tv(l.name)}</span>
                  <span className={styles.meta}>
                    {quality && <Badge tone={l.quality === 'Poor' ? 'red' : 'cyan'}>{quality}</Badge>}
                    {l.condition !== 'Normal' && <Badge tone="red">{CONDITION_LABEL[l.condition]}</Badge>}
                    {l.stock != null && <span>{t('estoque', 'stock')} {l.stock}</span>}
                    {l.book && <span>{l.book}{l.page ? ` p.${l.page}` : ''}</span>}
                  </span>
                </div>
                <b className={styles.price}>{formatEb(l.price)}</b>
                {canBuy && market.open && l.itemId != null && (
                  <span className={styles.buy}>
                    <NumberInput aria-label={t('Quantidade', 'Quantity')} className={styles.qty} value={qty[l.id] ?? 1} min={1} max={l.stock ?? 99}
                      onChange={(v) => setQty((old) => ({ ...old, [l.id]: v ?? 1 }))} />
                    {onHaggle && market.haggleRank > 0 && !haggles[l.id] && (
                      <Button variant="ghost" disabled={buying != null} onClick={() => void onHaggle(l).then((h) => setHaggles((o) => ({ ...o, [l.id]: h }))).catch(() => undefined)}>
                        {t('Pechinchar', 'Haggle')}
                      </Button>
                    )}
                    <Button disabled={buying != null} onClick={() => void buy(l)}>{buying === l.id ? '…' : t('Comprar', 'Buy')}</Button>
                  </span>
                )}
                {haggles[l.id] && (
                  <div className={styles.haggle}>
                    <span className={styles.muted}>{tv(haggles[l.id].summary)}</span>
                    {haggles[l.id].success && (
                      <Select aria-label={t('Acordo', 'Deal')} value={deals[l.id] ?? ''} onChange={(e) => setDeals((o) => ({ ...o, [l.id]: e.target.value }))}>
                        <option value="">{t('Sem acordo', 'No deal')}</option>
                        {haggles[l.id].deals.filter((d) => d.applies).map((d) => <option key={d.id} value={d.id}>{tv(d.label)}</option>)}
                      </Select>
                    )}
                  </div>
                )}
              </div>
            );
          })}
        </section>
      ))}
    </div>
  );
}
