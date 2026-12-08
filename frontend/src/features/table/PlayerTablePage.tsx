import { useEffect, useMemo, useRef, useState, type CSSProperties } from 'react';
import { useNavigate, useParams } from 'react-router';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { problemMessage } from '../../api/characters';
import { playerApi, tableKeys } from '../../api/table';
import type { PlayerEncounter, PlayerState, RollKind, SceneView, TableMessage, TableVisibility } from '../../api/tableTypes';
import { Button, EmptyState, IconButton, Spinner } from '../../components/ui/ui';
import { Dices, IdCard, Volume2, VolumeX } from 'lucide-react';
import { readCharacterFile } from '../../api/characters';
import { useToast } from '../../state/ToastContext';
import { lang, t, tv } from '../../i18n';
import type { BoardCallbacks, BoardData, BoardTool, TemplateDraft } from './board/BoardController';
import { hasSavedDraft, readDraft, saveDraft } from './templates';
import { BoardToolbar } from './board/BoardToolbar';
import { TOOL_HINT } from './board/toolHints';
import { TableBoard, type BoardHandle } from './board/TableBoard';
import { ChatPanel } from './chat/ChatPanel';
import { CharacterPanel, InitiativePanel } from './PlayerPanels';
import { PlayerSheetPanel } from './PlayerSheetPanel';
import { fromPlayerFighter } from './tokens';
import { forgetSeat, isRefusedKey, rememberSeat, savedSeat } from './lobby';
import { LangSwitch } from './LangSwitch';
import { PanelHandle } from './PanelHandle';
import { RulesDialog } from './RulesDialog';
import { AimBar, SceneStrip } from './SceneStrip';
import { PendingCard } from './PendingCard';
import { MySheetDialog } from './MySheetDialog';
import { ImagesTab } from './ImagesTab';
import { PlayerMarketTab } from './TableMarket';
import { GameClockBar } from './GameClockBar';
import { gameClockKey } from '../../api/characters';
import { fitInitial, inputOf, snapHalf } from './images';
import { PORTRAIT_LIMITS, prepareImage } from '../../lib/portrait';
import { DiceColorPicker } from './DiceColorPicker';
import { MusicPlayer } from './music/MusicPlayer';
import { setSeatContext } from '../../api/client';
import { buildStrip } from './strip';
import { aimFor, attackSummary, fighterIdOf } from './aim';
import { useQuickAttack } from './useQuickAttack';
import { useAttackFx } from './useAttackFx';
import { useTablePrefs } from './tablePrefs';
import { DiceTray, type DiceTrayHandle } from './dice3d/DiceTray';
import { throwOf } from './dice3d/dice';
import { NO_SELECTION, useBoardKeys, type Selection } from './useBoardKeys';
import { PLAYER_PANELS, playerColumns } from './panels';
import { usePanels } from './usePanels';
import { HUB_TEXT, useTableHub } from './useTableHub';
import styles from './Table.module.css';

type Tab = 'character' | 'sheet' | 'initiative' | 'images' | 'chat' | 'market';

// /mesa/j/:token, through the GM's tunnel. Lives outside the app shell: the players' port only answers the
// table, so nothing here can call the catalog or the sheets API.
export function PlayerTablePage() {
  const { token = '' } = useParams();
  const api = useMemo(() => playerApi(token), [token]);
  const client = useQueryClient();
  const toast = useToast();
  const board = useRef<BoardHandle>(null);
  const shownRef = useRef<number | null>(null);
  const [tab, setTab] = useState<Tab>('character');
  const [tool, setTool] = useState<BoardTool>('select');
  const [savedDraft, setDraftState] = useState<TemplateDraft>(readDraft);
  // A player's areas start in the seat's color; once they pick another, theirs wins.
  const [ownColor, setOwnColor] = useState(hasSavedDraft);
  const setDraft = (next: TemplateDraft) => {
    if (next.color !== draft.color) setOwnColor(true);
    setDraftState(next);
    saveDraft(next);
  };
  const [selection, setSelection] = useState<Selection>(NO_SELECTION);
  const [tablesOpen, setTablesOpen] = useState(false);
  const [sheetOpen, setSheetOpen] = useState(false);
  // Every API call of this screen carries the seat key (the "Minha ficha" popup reaches the character API with it).
  useEffect(() => { setSeatContext(token); return () => setSeatContext(null); }, [token]);

  const navigate = useNavigate();
  const [panels, setPanels] = usePanels('ncdb.table.player-panels', PLAYER_PANELS);
  const state = useQuery({ queryKey: tableKeys.player(token), queryFn: api.state, retry: false });
  const denied = isRefusedKey(state.error);
  // The general link enters this seat again directly; a key that stopped working (released, revoked) is dropped.
  useEffect(() => { if (state.isSuccess) rememberSeat(token); }, [state.isSuccess, token]);
  useEffect(() => { if (denied && savedSeat() === token) forgetSeat(); }, [denied, token]);
  const encounter = useQuery({ queryKey: tableKeys.playerEncounter(token), queryFn: api.encounter, enabled: state.isSuccess });
  const character = useQuery({ queryKey: tableKeys.playerCharacter(token), queryFn: api.character, enabled: state.isSuccess });
  // The full sheet loads when its tab opens, and again each time it is opened.
  const sheet = useQuery({ queryKey: tableKeys.playerSheet(token), queryFn: api.sheet, enabled: state.isSuccess && tab === 'sheet' });
  const messages = useQuery({ queryKey: tableKeys.playerMessages(token), queryFn: api.messages, enabled: state.isSuccess });
  const party = useQuery({ queryKey: tableKeys.playerParty(token), queryFn: api.party, enabled: state.isSuccess });
  // The hub says when it changes; the poll catches sales the GM makes on the market page.
  const market = useQuery({ queryKey: tableKeys.playerMarket(token), queryFn: api.market, enabled: state.isSuccess, refetchInterval: 30_000 });
  const [armorBusy, setArmorBusy] = useState(false);
  const [turnBusy, setTurnBusy] = useState(false);
  const [pendingBusy, setPendingBusy] = useState(false);
  const [imageBusy, setImageBusy] = useState(false);

  const setScene = (scene: SceneView | null) => {
    const before = client.getQueryData<PlayerState>(tableKeys.player(token));
    client.setQueryData<PlayerState>(tableKeys.player(token), (old) => (old ? { ...old, scene } : old));
    // Another scene, or another fight linked to it: the fight on screen changes too.
    if (before?.scene?.id !== scene?.id || before?.scene?.encounterId !== scene?.encounterId)
      void client.invalidateQueries({ queryKey: tableKeys.playerEncounter(token) });
    void client.invalidateQueries({ queryKey: tableKeys.playerParty(token) });
  };

  const [prefs, setPrefs] = useTablePrefs();
  const playAttack = useAttackFx(board, prefs);
  const dice = useRef<DiceTrayHandle>(null);
  // The hub's handlers outlive renders: they read the scene and the fight on screen through this.
  const live = useRef<{ scene: SceneView | null; queue: readonly { id: string; characterId: number | null }[] }>({ scene: null, queue: [] });

  const hub = useTableHub(token, {
    scene: setScene,
    encounter: (e) => {
      client.setQueryData(tableKeys.playerEncounter(token), e as PlayerEncounter | null);
      // A hit or a heal changes the sheet too, and the party's numbers (and the open "Minha ficha" popup).
      void client.invalidateQueries({ queryKey: tableKeys.playerCharacter(token) });
      const own = client.getQueryData<PlayerState>(tableKeys.player(token))?.seat?.characterId;
      if (own != null) void client.invalidateQueries({ queryKey: ['characters', own] });
      void client.invalidateQueries({ queryKey: tableKeys.playerParty(token) });
      void client.invalidateQueries({ queryKey: tableKeys.playerSheet(token) });
    },
    message: (m) => {
      const known = client.getQueryData<TableMessage[]>(tableKeys.playerMessages(token))?.some((x) => x.id === m.id) ?? false;
      client.setQueryData<TableMessage[]>(tableKeys.playerMessages(token),
        (old = []) => (old.some((x) => x.id === m.id) ? old.map((x) => (x.id === m.id ? m : x)) : [...old, m].slice(-300)));
      if (known) return;
      if (m.kind === 'Attack' && m.attack) playAttack(m.attack, live.current.scene, live.current.queue);
      const thrown = prefs.dice3d ? throwOf(m) : null;
      if (thrown) dice.current?.roll(thrown);
    },
    tokenDrag: (d) => { if (d.sceneId === shownRef.current) board.current?.showDrag(d.tokenId, d.x, d.y); },
    ping: (p) => { if (p.sceneId === shownRef.current) board.current?.showPing(p); },
    imageDrag: (d) => { if (d.sceneId === shownRef.current) board.current?.showImageDrag(d.imageId, d); },
    party: ({ characterId }) => {
      void client.invalidateQueries({ queryKey: tableKeys.playerParty(token) });
      // The player's own sheet changed elsewhere (the GM's app, the popup): their panels follow.
      if (characterId != null && characterId === client.getQueryData<PlayerState>(tableKeys.player(token))?.seat?.characterId) {
        void client.invalidateQueries({ queryKey: tableKeys.playerCharacter(token) });
        void client.invalidateQueries({ queryKey: tableKeys.playerSheet(token) });
        // The open "Minha ficha" popup follows changes made elsewhere (the GM's app, the fight).
        void client.invalidateQueries({ queryKey: ['characters', characterId] });
      }
    },
    chatReset: () => client.setQueryData<TableMessage[]>(tableKeys.playerMessages(token), []),
    market: () => void client.invalidateQueries({ queryKey: tableKeys.playerMarket(token) }),
    clock: (c) => {
      client.setQueryData(gameClockKey, c);
      void client.invalidateQueries({ queryKey: tableKeys.playerSheet(token) });
      void client.invalidateQueries({ queryKey: ['characters'] });
    },
    music: (music) => client.setQueryData<PlayerState>(tableKeys.player(token), (old) => (old ? { ...old, music } : old)),
    resync: () => void client.invalidateQueries({ queryKey: tableKeys.player(token) }),
  }, state.isSuccess);

  const seat = state.data?.seat;
  const draft: TemplateDraft = ownColor || !seat ? savedDraft : { ...savedDraft, color: seat.color };
  const scene = state.data?.scene ?? null;
  // The selected image, tied to its scene: image ids repeat across scenes (I1), so another scene starts with none.
  const [imageSel, setImageSel] = useState<{ scene: number; id: string } | null>(null);
  const selectedImage = imageSel && imageSel.scene === scene?.id ? imageSel.id : null;
  const setSelectedImage = (id: string | null) => setImageSel(id && scene ? { scene: scene.id, id } : null);
  useEffect(() => { shownRef.current = scene?.id ?? null; }, [scene?.id]);
  useEffect(() => { live.current = { scene, queue: encounter.data?.queue ?? [] }; });
  const queue = useMemo(() => encounter.data?.queue ?? [], [encounter.data]);
  const own = queue.find((f) => f.own) ?? null;
  const quick = useQuickAttack(
    (aim, targetId) => api.attack({ weapon: aim.weapon.key, mode: aim.mode, targetIds: [targetId], weaponMode: aim.weapon.modeId ?? null, luck: aim.luck ?? 0, rerollLuck: aim.rerollLuck ?? false }),
    (result) => toast.notify(result.attack ? attackSummary(result.attack)
      : result.pending?.step === 'Defense' ? t(`${result.pending.targetName} decide se esquiva…`, `${result.pending.targetName} chooses whether to dodge…`)
      : t('Dois 6! Falta rolar a Critical Injury.', 'Two 6s! The Critical Injury roll is next.')),
    (e) => toast.notify(problemMessage(e), 'error'));

  // While aiming, the board lights up the shooter and the target.
  const aim = quick.aim;
  const aimTokens = useMemo(() => (aim && scene ? scene.tokens.filter((tk) => {
    const id = fighterIdOf(tk, queue);
    return id != null && (id === aim.attackerId || id === aim.targetId);
  }).map((tk) => tk.id) : null), [aim, scene, queue]);
  const fighters = useMemo(() => new Map((encounter.data?.queue ?? []).map((f) => [f.id, fromPlayerFighter(f)])), [encounter.data]);
  const data: BoardData | null = useMemo(() => scene ? {
    scene,
    fighters,
    activeCombatantId: encounter.data?.activeId ?? null,
    selectedTokens: aimTokens ?? selection.tokens,
    selectedTemplates: aimTokens ? [] : selection.templates,
    // Any player's area (a grenade that went off) is anyone's to move or clear; the GM's stay the GM's.
    canMoveTemplate: (tpl) => !tpl.locked && tpl.ownerSeatId != null,
    gm: false,
    lang,
    selectedImage,
  } : null, [scene, fighters, encounter.data, selection, aimTokens, selectedImage]);

  const run = async (fn: () => Promise<SceneView | unknown>) => {
    try {
      const result = await fn();
      if (result && typeof result === 'object' && 'tokens' in result) setScene(result as SceneView);
    } catch (e) {
      toast.notify(problemMessage(e), 'error');
    }
  };

  const strip = useMemo(() => buildStrip(scene?.tokens ?? [], party.data ?? [], new Map((encounter.data?.queue ?? []).map((f) => [f.id, f])),
    // In a fight the cards follow the Initiative order.
    encounter.data?.queue),
    [scene?.tokens, party.data, encounter.data]);
  const myToken = scene?.tokens.find((tk) => tk.controllable && seat?.characterId != null && tk.characterId === seat.characterId)
    ?? scene?.tokens.find((tk) => tk.controllable);

  const callbacks: BoardCallbacks = {
    onSelect: (tokens, templates) => {
      // While aiming, a click on a token picks the target instead of selecting it.
      if (quick.aim) {
        const tk = tokens.length === 1 && templates.length === 0 ? scene?.tokens.find((x) => x.id === tokens[0]) : undefined;
        if (tk) quick.target(fighterIdOf(tk, queue));
        return;
      }
      setSelectedImage(null);
      setSelection({ tokens, templates });
    },
    onTokenDrag: (id, x, y) => { if (scene) hub.dragToken(scene.id, id, x, y); },
    onMoveDrop: (tokens, templates) => {
      if (tokens.length === 1 && templates.length === 0) void run(() => api.moveToken(tokens[0].id, { x: tokens[0].x, y: tokens[0].y }));
      else void run(() => api.batch({ moveTokens: tokens, moveTemplates: templates }));
    },
    onTemplatePlace: (x, y, angle) => void run(() => api.addTemplate({ shape: draft.shape, x, y, sizeMeters: draft.sizeMeters, angle, color: draft.color })),
    onPing: (x, y) => { if (scene) hub.ping(scene.id, x, y); },
    onTokenPlace: (x, y) => { setTool('select'); void run(() => api.placeToken(x, y)); },
    onImageSelect: (id) => { setSelectedImage(id); setSelection(NO_SELECTION); },
    onImageDrag: (id, rect) => { if (scene) hub.dragImage(scene.id, id, rect); },
    onImageChange: (id, rect) => {
      const img = scene?.images?.find((i) => i.id === id);
      if (img) void run(() => api.updateImage(id, inputOf(img, rect)));
    },
  };

  // A player clears players' areas; tokens stay (only the GM removes them).
  const deletable = (scene?.templates ?? []).filter((tp) => selection.templates.includes(tp.id) && tp.ownerSeatId != null && !tp.locked).map((tp) => tp.id);
  const removeSelection = () => {
    const image = scene?.images?.find((i) => i.id === selectedImage && i.editable);
    if (image) {
      if (window.confirm(t(`Apagar "${image.name}"?`, `Delete "${image.name}"?`))) void run(async () => { const v = await api.removeImage(image.id); setSelectedImage(null); return v; });
      return;
    }
    if (deletable.length === 0) return;
    void run(async () => { const v = await api.batch({ removeTemplates: deletable }); setSelection(NO_SELECTION); return v; });
  };
  const selectAll = () => {
    if (!scene) return;
    setImageSel(null);
    setSelection({
      tokens: scene.tokens.filter((tk) => tk.controllable && !tk.locked).map((tk) => tk.id),
      templates: scene.templates.filter((tp) => tp.ownerSeatId != null && !tp.locked).map((tp) => tp.id),
    });
  };
  useBoardKeys({ onDelete: removeSelection, onSelectAll: selectAll, onClear: () => { if (quick.aim) quick.cancel(); else { setImageSel(null); setSelection(NO_SELECTION); } } });

  // A pending attack's step answered by this seat (its dodge, its Critical Injury roll): the fight comes back.
  const answerPending = (step: () => Promise<PlayerEncounter>) => {
    setPendingBusy(true);
    void run(async () => { client.setQueryData(tableKeys.playerEncounter(token), await step()); }).finally(() => setPendingBusy(false));
  };

  // A reload: the fight (in one) or the character's weapons (out of one) come back from the server.
  const reloadWeapon = (weapon: string, magazine?: string) => void run(async () => {
    const result = await api.reload(weapon, magazine);
    if (result.encounter) client.setQueryData(tableKeys.playerEncounter(token), result.encounter);
    if (result.character) client.setQueryData(tableKeys.playerCharacter(token), result.character);
    toast.notify(t('Recarregada.', 'Reloaded.'));
  });

  // Same as a reload: an Action on its Turn in a fight.
  const switchMode = (weapon: string, mode: string) => void run(async () => {
    const result = await api.switchMode(weapon, mode);
    if (result.encounter) client.setQueryData(tableKeys.playerEncounter(token), result.encounter);
    if (result.character) client.setQueryData(tableKeys.playerCharacter(token), result.character);
    toast.notify(t('Modo trocado.', 'Mode switched.'));
  });

  // A roll with LUCK spends it on the sheet: the panel's LUCK left follows.
  const refreshLuck = () => void client.invalidateQueries({ queryKey: tableKeys.playerCharacter(token) });
  const roll = (formula: string, kind: RollKind, label: string | null, visibility: TableVisibility, luck = 0, rerollLuck = false) =>
    run(async () => { await api.roll({ formula, kind, label, visibility, luck, fromSheet: true, rerollLuck }); if (luck || rerollLuck) refreshLuck(); setTab('chat'); });

  if (state.isLoading) return <div className={styles.gate}><Spinner /></div>;
  if (state.error) {
    return (
      <div className={styles.gate}>
        <div className={styles.gateCard}>
          <span className={styles.brand}>Night City // {t('Mesa', 'Table')}</span>
          <h1>{denied ? t('Convite inválido', 'Invalid invite') : t('Sem sinal', 'No signal')}</h1>
          <p className={styles.muted}>
            {denied
              ? t('Este link não vale mais: o mestre liberou ou revogou o lugar. Escolha seu personagem de novo ou peça um link novo.', 'This link no longer works: the GM released or revoked the seat. Pick your character again or ask for a new link.')
              : t('Não deu para falar com a mesa do mestre. O túnel pode ter fechado ou trocado de endereço.', 'Couldn\'t reach the GM\'s table. The tunnel may have closed or changed address.')}
          </p>
          {denied
            ? <Button onClick={() => navigate('/mesa/j/', { replace: true })}>{t('Escolher personagem', 'Pick a character')}</Button>
            : <Button onClick={() => state.refetch()}>{t('Tentar de novo', 'Try again')}</Button>}
        </div>
      </div>
    );
  }

  // The seat's own token: its character's, or (without one) the token it owns. The server allows one per scene.
  const hasOwnToken = !!seat && !!scene?.tokens.some((tk) => (seat.characterId != null ? tk.characterId === seat.characterId : tk.ownerSeatId === seat.id));

  return (
    <div className={styles.playerScreen}>
      <header className={styles.playerHeader}>
        <span className={styles.brand}>Night City // {scene?.name ?? t('Mesa', 'Table')}</span>
        <span className={styles.row}>
          {seat && <span className={styles.row}><span className={styles.swatch} style={{ background: seat.color }} /><strong>{seat.label}</strong></span>}
          <span className={styles.status}>
            <span className={`${styles.dot} ${hub.status === 'online' ? styles.dotOn : hub.status === 'offline' ? styles.dotOff : styles.dotWarn}`} />
            {HUB_TEXT[hub.status]}
          </span>
          {hub.status === 'offline' && <Button variant="ghost" onClick={hub.reconnect}>{t('Reconectar', 'Reconnect')}</Button>}
          {seat?.characterId != null && (
            <Button icon={<IdCard size={15} />} onClick={() => setSheetOpen(true)}>{t('Minha ficha', 'My sheet')}</Button>
          )}
          <LangSwitch />
        </span>
      </header>
      <div className={styles.playerBody} style={{ '--cols': playerColumns(panels) } as CSSProperties}>
        <section className={`${styles.stage} ${styles.colMain}`}>
          <BoardToolbar tool={tool} onTool={setTool} draft={draft} onDraft={setDraft} board={board} onSelectAll={scene ? selectAll : undefined} onTables={() => setTablesOpen(true)}>
            {scene && !hasOwnToken && (
              <Button variant={tool === 'token' ? 'primary' : 'ghost'} onClick={() => setTool(tool === 'token' ? 'select' : 'token')}>
                {tool === 'token' ? t('Cancelar', 'Cancel') : t('Pôr meu token', 'Place my token')}
              </Button>
            )}
            <IconButton label={prefs.dice3d ? t('Dados 3D: ligados', '3D dice: on') : t('Dados 3D: desligados', '3D dice: off')} active={prefs.dice3d}
              onClick={() => setPrefs({ dice3d: !prefs.dice3d })}><Dices size={17} /></IconButton>
            {seat && (
              <DiceColorPicker value={seat.diceColor ?? seat.color}
                onChange={(color) => void run(async () => {
                  const updated = await api.setDiceColor(color);
                  client.setQueryData<PlayerState>(tableKeys.player(token), (old) => (old ? { ...old, seat: updated } : old));
                })} />
            )}
            <IconButton label={prefs.sound ? t('Som da mesa: ligado', 'Table sound: on') : t('Som da mesa: desligado', 'Table sound: off')} active={prefs.sound}
              onClick={() => setPrefs({ sound: !prefs.sound })}>{prefs.sound ? <Volume2 size={17} /> : <VolumeX size={17} />}</IconButton>
            {deletable.length > 0 && <Button variant="ghost" onClick={removeSelection}>{deletable.length === 1 ? t('Apagar área', 'Delete area') : t(`Apagar ${deletable.length} áreas`, `Delete ${deletable.length} areas`)}</Button>}
          </BoardToolbar>
          <div className={styles.boardArea}>
            {scene && <DiceTray ref={dice} sound={prefs.sound} />}
            <MusicPlayer music={state.data?.music ?? null} prefs={prefs} onPrefs={setPrefs} />
            {scene ? <TableBoard ref={board} data={data} tool={tool} draft={draft} callbacks={callbacks} /> : (
              <EmptyState title={t('Aguardando o mestre', 'Waiting for the GM')}>{t('O mestre ainda não mostrou nenhuma cena.', 'The GM hasn\'t shown a scene yet.')}</EmptyState>
            )}
            {scene && <span className={styles.hint}>{TOOL_HINT[tool]}</span>}
          </div>
          {scene && encounter.data?.pending && (
            <PendingCard pending={encounter.data.pending} mine={encounter.data.pendingMine ?? false} gm={false} busy={pendingBusy}
              onDodge={(dodge, move) => answerPending(() => api.defense(dodge, move))}
              onCritical={() => answerPending(() => api.critical())} />
          )}
          {scene && quick.aim && (
            <AimBar aim={quick.aim} busy={quick.busy} targetName={queue.find((f) => f.id === quick.aim!.targetId)?.name ?? null}
              onMode={quick.mode} onWeaponMode={quick.weaponMode} onFire={() => void quick.shoot()} onCancel={quick.cancel}
              luckAvailable={queue.find((f) => f.id === quick.aim!.attackerId)?.luckAvailable ?? null} onLuck={quick.luck} onReserve={quick.reserve} />
          )}
          {scene && (
            <SceneStrip entries={strip} selected={selection.tokens} aim={quick.aim}
              sheetOf={(e) => (seat?.characterId != null && e.characterId === seat.characterId ? () => setSheetOpen(true) : null)}
              onPick={(e) => { if (quick.aim) quick.target(fighterIdOf(e, queue)); else { setImageSel(null); setSelection({ tokens: [e.tokenId], templates: [] }); } }}
              weaponsOf={(e) => own && fighterIdOf(e, queue) === own.id
                ? { weapons: own.weapons ?? [], blocked: encounter.data?.activeId === own.id ? null : t('Aguarde seu turno para atacar.', 'Wait for your Turn to attack.') }
                : null}
              onWeapon={(_e, w, modeId) => { if (own) quick.start(aimFor(own.id, own.name, w, modeId)); }}
              onReload={(_e, w, magazine) => reloadWeapon(w.key, magazine)}
              onSwitch={(_e, w, mode) => switchMode(w.key, mode)}
              onUnjam={(_e, w) => void run(async () => { client.setQueryData(tableKeys.playerEncounter(token), await api.unjam(w.key)); })}
              onPickUp={(_e, w) => void run(async () => { client.setQueryData(tableKeys.playerEncounter(token), await api.pickUp(w.key)); })} />
          )}
        </section>
        <PanelHandle className={styles.handleRight} panel="right" width={panels.right} limits={PLAYER_PANELS.right} open={panels.rightOpen}
          onResize={(right) => setPanels({ right })} onToggle={() => setPanels({ rightOpen: !panels.rightOpen })} />
        <aside className={`${styles.column} ${styles.colRight} ${panels.rightOpen ? '' : styles.collapsed}`}>
          <GameClockBar gm={false} />
          <div className={styles.tabs} role="tablist">
            {([['character', t('Personagem', 'Character')], ['sheet', t('Ficha', 'Sheet')], ['initiative', t('Iniciativa', 'Initiative')], ['images', t('Imagens', 'Images')], ['chat', 'Chat'], ...(market.data ? [['market', t('Mercado', 'Market')]] : [])] as [Tab, string][]).map(([id, label]) => (
              <Button key={id} role="tab" aria-selected={tab === id} variant={tab === id ? 'primary' : 'ghost'} onClick={() => setTab(id)}>{label}</Button>
            ))}
          </div>
          {tab === 'character' && (
            <CharacterPanel character={character.data ?? null} encounter={encounter.data ?? null} token={myToken} onRoll={roll} busy={armorBusy}
              onAim={(w, mode, modeId) => { if (own) quick.start(modeId ? aimFor(own.id, own.name, w, modeId) : { ...aimFor(own.id, own.name, w), mode }); }}
              onReload={reloadWeapon}
              onSwitch={switchMode}
              onImport={(file) => void run(async () => {
                // The file exported on the player's PC; the server checks the format, overwrites the GM's copy when
                // it has the same uid and links it to this seat.
                const hadSheet = character.data != null;
                const content = await readCharacterFile(file);
                await api.importCharacter(content);
                await client.invalidateQueries({ queryKey: ['table', 'player', token] });
                toast.notify(hadSheet
                  ? t('Ficha atualizada pelo seu arquivo.', 'Sheet updated from your file.')
                  : t('Ficha importada e ligada ao seu lugar.', 'Sheet imported and linked to your seat.'));
              })}
              onPickUp={(weapon) => void run(async () => { client.setQueryData(tableKeys.playerEncounter(token), await api.pickUp(weapon)); })}
              onUnjam={(weapon) => void run(async () => { client.setQueryData(tableKeys.playerEncounter(token), await api.unjam(weapon)); toast.notify(t('Destravada.', 'Unjammed.')); })}
              onCyber={(slug, targets) => void run(async () => { client.setQueryData(tableKeys.playerEncounter(token), await api.cyber(slug, targets)); })}
              onCyberUse={(slug) => void run(async () => { await api.cyberUse(slug); })}
              onArmor={(location, delta) => {
                setArmorBusy(true);
                void run(async () => {
                  const updated = await api.armor(location, delta);
                  client.setQueryData(tableKeys.playerCharacter(token), updated);
                  void client.invalidateQueries({ queryKey: tableKeys.playerParty(token) });
                  void client.invalidateQueries({ queryKey: tableKeys.playerEncounter(token) });
                }).finally(() => setArmorBusy(false));
              }}
              onTurn={(delta) => { if (myToken) void run(() => api.moveToken(myToken.id, { x: myToken.x, y: myToken.y, rotation: (myToken.rotation + delta + 360) % 360 })); }}
              onPlaceToken={scene && !hasOwnToken ? () => {
                const centre = board.current?.centerCell() ?? { x: 5, y: 5 };
                void run(() => api.placeToken(Math.floor(centre.x), Math.floor(centre.y)));
              } : undefined} />
          )}
          {tab === 'sheet' && (sheet.isLoading ? <Spinner /> : <PlayerSheetPanel sheet={sheet.data ?? null} onOpen={seat?.characterId != null ? () => setSheetOpen(true) : undefined} />)}
          {tab === 'images' && scene && (
            <ImagesTab images={scene.images ?? []} selected={selectedImage} gm={false} mySeatId={seat?.id} limit={10} busy={imageBusy}
              ownerName={(seatId) => (seatId == null ? t('Mestre', 'GM') : seatId === seat?.id ? t('Você', 'You')
                : party.data?.find((p) => p.seatId === seatId)?.name ?? t('Outro jogador', 'Another player'))}
              onSelect={(id) => { setSelectedImage(id); setSelection(NO_SELECTION); }}
              onAdd={(file) => {
                setImageBusy(true);
                void run(async () => {
                  const prepared = await prepareImage(file, PORTRAIT_LIMITS);
                  const media = await api.uploadMedia(prepared.file);
                  const centre = board.current?.centerCell() ?? { x: 5, y: 5 };
                  return api.addImage({ mediaId: media.id, name: file.name.replace(/\.[^.]+$/, ''),
                    x: snapHalf(centre.x), y: snapHalf(centre.y),
                    ...fitInitial(prepared.width, prepared.height) });
                }).finally(() => setImageBusy(false));
              }}
              onChange={(img, input) => void run(() => api.updateImage(img.id, input))}
              onOrder={(id, above) => void run(() => api.orderImage(id, above))}
              onRemove={(img) => void run(async () => { const v = await api.removeImage(img.id); if (selectedImage === img.id) setSelectedImage(null); return v; })} />
          )}
          {tab === 'initiative' && (
            <InitiativePanel encounter={encounter.data ?? null} busy={turnBusy || !!encounter.data?.pending}
              onEndTurn={() => {
                setTurnBusy(true);
                void run(async () => { client.setQueryData(tableKeys.playerEncounter(token), await api.endTurn()); }).finally(() => setTurnBusy(false));
              }} />
          )}
          {tab === 'market' && (
            <PlayerMarketTab market={market.data ?? null} canBuy={seat?.characterId != null}
              onHaggle={(listing) => api.haggle(listing.id).catch((e) => { toast.notify(problemMessage(e), 'error'); throw e; })}
              onBuy={async (listing, quantity, haggle) => {
                try {
                  const r = await api.buy(listing.id, quantity, haggle);
                  client.setQueryData(tableKeys.playerMarket(token), r.market);
                  toast.notify(t(`Comprou ${r.delivered}× ${tv(r.item)} por ${r.total} eb.`, `Bought ${r.delivered}× ${tv(r.item)} for ${r.total} eb.`), 'success');
                } catch (e) {
                  toast.notify(problemMessage(e), 'error');
                }
              }} />
          )}
          {tab === 'chat' && (
            <ChatPanel gm={false} messages={messages.data ?? []}
              onSend={(text, visibility) => api.send({ text, visibility })}
              onRoll={async (formula, kind, visibility, _target, luck, rerollLuck) => { await api.roll({ formula, kind, visibility, luck, rerollLuck }); if (luck || rerollLuck) refreshLuck(); }}
              luckAvailable={character.data ? character.data.luckAvailable : undefined} mySeatId={seat?.id}
              onReroll={(id) => api.reroll(id)}
              onRerollAttack={(a) => api.rerollAttack(a.seq)} />
          )}
        </aside>
      </div>
      <RulesDialog open={tablesOpen} onClose={() => setTablesOpen(false)} load={api.rules} />
      {seat?.characterId != null && <MySheetDialog characterId={seat.characterId} open={sheetOpen} onClose={() => setSheetOpen(false)}
        onBackup={async () => { client.setQueryData(tableKeys.playerEncounter(token), await api.backup()); }}
        onRoll={async (formula, label, luck, rerollLuck) => { await api.roll({ formula, kind: 'Check', label, visibility: 'Public', fromSheet: true, luck, rerollLuck }); if (luck || rerollLuck) refreshLuck(); }} />}
    </div>
  );
}
