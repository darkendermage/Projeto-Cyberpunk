import { API_BASE, ApiError, request } from './client';
import { locale, t } from '../i18n';
import type { GameClock } from './characterTypes';
import type { HaggleResult } from './nightMarketTypes';
import type {
  ArmorLocation, ClaimResult, Lobby, MediaInfo, PartyMember, PlayerCharacter, PlayerSheet, PlayerEncounter, PlayerSeat, PlayerState, RollRequest, SceneBatch, SceneGrid, SceneSummary, SceneView, Seat,
  SendMessage, TableMessage, TableRules, TemplateInput, QuickAttack, BarrierRequest, TokenInput, TokenMove, TunnelStatus, QuickAttackResult, TableSession, TableMusicState, ImageInput, TableRewardResult,
  TableMarketState, PlayerMarket, TableMarketBuyResult,
} from './tableTypes';

const json = (body: unknown) => JSON.stringify(body);

/** The GM's side of the virtual table (only on the GM's port). */
export const tableApi = {
  scenes: () => request<SceneSummary[]>('/table/scenes'),
  scene: (id: number, signal?: AbortSignal) => request<SceneView>(`/table/scenes/${id}`, { signal }),
  createScene: (name: string) => request<SceneView>('/table/scenes', { method: 'POST', body: json({ name }) }),
  updateScene: (id: number, body: { version: number; name: string; grid: SceneGrid;
      backgroundMediaId: string | null; backgroundWidth: number; backgroundHeight: number;
      encounterId: number | null }) =>
    request<SceneView>(`/table/scenes/${id}`, { method: 'PUT', body: json(body) }),
  duplicateScene: (id: number) => request<SceneView>(`/table/scenes/${id}/duplicate`, { method: 'POST' }),
  deleteScene: (id: number) => request<void>(`/table/scenes/${id}`, { method: 'DELETE' }),
  activateScene: (id: number) => request<SceneView>(`/table/scenes/${id}/activate`, { method: 'POST' }),
  reorderScenes: (ids: number[]) => request<SceneSummary[]>('/table/scenes/reorder', { method: 'POST', body: json({ ids }) }),
  addToken: (id: number, token: TokenInput) => request<SceneView>(`/table/scenes/${id}/tokens`, { method: 'POST', body: json(token) }),
  addBarrier: (id: number, barrier: BarrierRequest) => request<SceneView>(`/table/scenes/${id}/barriers`, { method: 'POST', body: json(barrier) }),
  damageBarrier: (id: number, tokenId: string, amount: number) =>
    request<SceneView>(`/table/scenes/${id}/barriers/${tokenId}/damage`, { method: 'POST', body: json({ amount }) }),
  batch: (id: number, body: SceneBatch) => request<SceneView>(`/table/scenes/${id}/batch`, { method: 'POST', body: json(body) }),
  /** The GM's quick attack with any fighter of the scene's fight; the distance comes from the map. */
  attack: (id: number, body: QuickAttack & { attackerId: string }) => request<QuickAttackResult>(`/table/scenes/${id}/attack`, { method: 'POST', body: json(body) }),
  party: (id: number) => request<PartyMember[]>(`/table/scenes/${id}/party`),
  rules: () => request<TableRules>('/table/rules'),
  addEncounterTokens: (id: number) => request<SceneView>(`/table/scenes/${id}/encounter-tokens`, { method: 'POST' }),
  /** A new fight from the chosen tokens, linked to the scene. */
  /** Switches on an implant of a fighter of the scene's fight (Sandevistan, Berserk...). */
  cyber: (sceneId: number, combatantId: string, slug: string, targets?: string[]) =>
    request<import('./encounterTypes').EncounterDetail>(`/table/scenes/${sceneId}/cyber`, { method: 'POST', body: json({ combatantId, slug, targets }) }),
  /** Any installed implant "used": a line in the chat with what it does. */
  cyberUse: (sceneId: number, combatantId: string, slug: string) =>
    request<import('./encounterTypes').EncounterDetail>(`/table/scenes/${sceneId}/cyber/use`, { method: 'POST', body: json({ combatantId, slug }) }),
  /** A past session's scenes, and copying one into the open session. */
  sessionScenes: (sessionId: number) => request<SceneSummary[]>(`/table/sessions/${sessionId}/scenes`),
  copySceneToCurrent: (sceneId: number) => request<SceneView>(`/table/scenes/${sceneId}/copy-to-current`, { method: 'POST' }),
  /** A past session becomes the open one again (the open one closes). */
  reopenSession: (sessionId: number) => request<TableSession>(`/table/sessions/${sessionId}/reopen`, { method: 'POST' }),
  /** Free rerolls already paid with reserved LUCK: a Check made from a PC's sheet, an attack of the scene's fight. */
  reroll: (messageId: number) => request<TableMessage>(`/table/rolls/${messageId}/reroll`, { method: 'POST' }),
  rerollAttack: (sceneId: number, seq: number) => request<QuickAttackResult>(`/table/scenes/${sceneId}/attack/reroll`, { method: 'POST', body: json({ seq }) }),
  endFight: (id: number) => request<SceneView>(`/table/scenes/${id}/fight/end`, { method: 'POST' }),
  /** End of session: the same eb and IP to each chosen character, with one reason. */
  reward: (body: { characterIds: number[]; money: number; ip: number; reason: string }) =>
    request<TableRewardResult>('/table/reward', { method: 'POST', body: json(body) }),
  /** The Night Market open to the players (marketId null closes it). */
  market: () => request<TableMarketState>('/table/market'),
  /** Moves the campaign clock (advance in seconds) or sets it. */
  moveClock: (body: { advance?: number; set?: number }) => request<GameClock>('/table/clock', { method: 'POST', body: json(body) }),
  shareMarket: (marketId: number | null) => request<TableMarketState>('/table/market', { method: 'PUT', body: json({ marketId }) }),
  startFight: (id: number, body: { name: string | null; tokens: { tokenId: string; side: 'Ally' | 'Enemy' }[] }) =>
    request<SceneView>(`/table/scenes/${id}/fight`, { method: 'POST', body: json(body) }),
  updateToken: (id: number, tokenId: string, token: TokenInput) =>
    request<SceneView>(`/table/scenes/${id}/tokens/${encodeURIComponent(tokenId)}`, { method: 'PUT', body: json(token) }),
  moveToken: (id: number, tokenId: string, move: TokenMove) =>
    request<SceneView>(`/table/scenes/${id}/tokens/${encodeURIComponent(tokenId)}/move`, { method: 'POST', body: json(move) }),
  removeToken: (id: number, tokenId: string) => request<SceneView>(`/table/scenes/${id}/tokens/${encodeURIComponent(tokenId)}`, { method: 'DELETE' }),
  addTemplate: (id: number, tpl: TemplateInput) => request<SceneView>(`/table/scenes/${id}/templates`, { method: 'POST', body: json(tpl) }),
  updateTemplate: (id: number, templateId: string, tpl: TemplateInput) =>
    request<SceneView>(`/table/scenes/${id}/templates/${encodeURIComponent(templateId)}`, { method: 'PUT', body: json(tpl) }),
  removeTemplate: (id: number, templateId: string) =>
    request<SceneView>(`/table/scenes/${id}/templates/${encodeURIComponent(templateId)}`, { method: 'DELETE' }),

  seats: () => request<Seat[]>('/table/seats'),
  onlineSeats: () => request<number[]>('/table/seats/online'),
  createSeat: (label: string, characterId: number | null) => request<Seat>('/table/seats', { method: 'POST', body: json({ label, characterId }) }),
  updateSeat: (id: number, body: { label: string; characterId: number | null; color: string }) =>
    request<Seat>(`/table/seats/${id}`, { method: 'PUT', body: json(body) }),
  revokeSeat: (id: number) => request<Seat>(`/table/seats/${id}/revoke`, { method: 'POST' }),
  /** Gives the seat back to the entrance with a new key; whoever held it is thrown out. */
  releaseSeat: (id: number) => request<Seat>(`/table/seats/${id}/release`, { method: 'POST' }),
  lobby: () => request<{ open: boolean }>('/table/lobby'),
  setLobby: (open: boolean) => request<{ open: boolean }>('/table/lobby', { method: 'PUT', body: json({ open }) }),

  messages: () => request<TableMessage[]>('/table/messages'),
  send: (body: SendMessage) => request<TableMessage>('/table/messages', { method: 'POST', body: json(body) }),
  roll: (body: RollRequest) => request<TableMessage>('/table/rolls', { method: 'POST', body: json(body) }),
  sessions: () => request<TableSession[]>('/table/sessions'),
  addImage: (sceneId: number, input: ImageInput) => request<SceneView>(`/table/scenes/${sceneId}/images`, { method: 'POST', body: json(input) }),
  updateImage: (sceneId: number, id: string, input: ImageInput) =>
    request<SceneView>(`/table/scenes/${sceneId}/images/${encodeURIComponent(id)}`, { method: 'PUT', body: json(input) }),
  orderImage: (sceneId: number, id: string, above: string | null) =>
    request<SceneView>(`/table/scenes/${sceneId}/images/${encodeURIComponent(id)}/order`, { method: 'POST', body: json({ above }) }),
  removeImage: (sceneId: number, id: string) => request<SceneView>(`/table/scenes/${sceneId}/images/${encodeURIComponent(id)}`, { method: 'DELETE' }),
  music: () => request<TableMusicState>('/table/music'),
  loadMusic: (body: { url: string; title: string | null }) => request<TableMusicState>('/table/music', { method: 'PUT', body: json(body) }),
  playMusic: (positionSeconds: number | null) => request<TableMusicState>('/table/music/play', { method: 'POST', body: json({ positionSeconds }) }),
  pauseMusic: () => request<TableMusicState>('/table/music/pause', { method: 'POST' }),
  seekMusic: (positionSeconds: number) => request<TableMusicState>('/table/music/seek', { method: 'POST', body: json({ positionSeconds }) }),
  nextMusic: () => request<TableMusicState>('/table/music/next', { method: 'POST' }),
  repeatMusic: (repeat: boolean) => request<TableMusicState>('/table/music/repeat', { method: 'POST', body: json({ repeat }) }),
  musicVolume: (volume: number) => request<TableMusicState>('/table/music/volume', { method: 'POST', body: json({ volume }) }),
  forgetRecentMusic: (body: { videoId: string | null; playlistId: string | null }) => request<TableMusicState>('/table/music/recent/forget', { method: 'POST', body: json(body) }),
  stopMusic: () => request<TableMusicState>('/table/music', { method: 'DELETE' }),
  gmDiceColor: () => request<{ color: string | null }>('/table/dice-color'),
  setGmDiceColor: (color: string | null) => request<{ color: string | null }>('/table/dice-color', { method: 'PUT', body: json({ color }) }),
  /** Ends the open session with this name and starts an empty chat. */
  newSession: (body: { name: string | null }) => request<TableSession>('/table/sessions', { method: 'POST', body: json(body) }),
  sessionMessages: (id: number) => request<TableMessage[]>(`/table/sessions/${id}/messages`),
  renameSession: (id: number, body: { name: string }) => request<TableSession>(`/table/sessions/${id}`, { method: 'PUT', body: json(body) }),
  deleteSession: (id: number) => request<void>(`/table/sessions/${id}`, { method: 'DELETE' }),

  tunnel: () => request<TunnelStatus>('/table/tunnel'),
  startTunnel: () => request<TunnelStatus>('/table/tunnel/start', { method: 'POST' }),
  stopTunnel: () => request<TunnelStatus>('/table/tunnel/stop', { method: 'POST' }),
  downloadTunnel: () => request<TunnelStatus>('/table/tunnel/download', { method: 'POST' }),

  /** Multipart upload of a map or token image (already shrunk by prepareImage). */
  upload: async (file: File): Promise<MediaInfo> => {
    const form = new FormData();
    form.append('file', file);
    let response: Response;
    try {
      response = await fetch(`${API_BASE}/table/media`, { method: 'POST', body: form, headers: { 'Accept-Language': locale } });
    } catch {
      throw new ApiError(0, { title: t('Não deu para enviar a imagem. Verifique se o programa está aberto.', 'Couldn\'t upload the image. Check that the program is open.') });
    }
    if (!response.ok) {
      let problem = { title: t(`Erro ${response.status}`, `Error ${response.status}`) } as { title?: string; errors?: Record<string, string[]> };
      try { problem = await response.json(); } catch { /* non-JSON */ }
      throw new ApiError(response.status, problem);
    }
    return response.json() as Promise<MediaInfo>;
  },
};

/** The general link's entrance: no seat key yet. */
export const lobbyApi = {
  list: () => request<Lobby>('/table/play/lobby'),
  claim: (seatId: number) => request<ClaimResult>(`/table/play/lobby/${seatId}/claim`, { method: 'POST' }),
  portraitUrl: (seatId: number) => `${API_BASE}/table/play/lobby/${seatId}/portrait`,
};

/** The player's side: every call carries the seat link token. */
export function playerApi(seat: string) {
  const headers = { 'X-Seat': seat };
  return {
    me: () => request<PlayerSeat>('/table/play/me', { headers }),
    state: () => request<PlayerState>('/table/play/state', { headers }),
    encounter: () => request<PlayerEncounter | undefined>('/table/play/encounter', { headers }).then((e) => e ?? null),
    character: () => request<PlayerCharacter | undefined>('/table/play/character', { headers }).then((c) => c ?? null),
    sheet: () => request<PlayerSheet | undefined>('/table/play/sheet', { headers }).then((c) => c ?? null),
    messages: () => request<TableMessage[]>('/table/play/messages', { headers }),
    send: (body: SendMessage) => request<TableMessage>('/table/play/messages', { method: 'POST', body: json(body), headers }),
    roll: (body: RollRequest) => request<TableMessage>('/table/play/rolls', { method: 'POST', body: json(body), headers }),
    moveToken: (tokenId: string, move: TokenMove) =>
      request<SceneView>(`/table/play/tokens/${encodeURIComponent(tokenId)}/move`, { method: 'POST', body: json(move), headers }),
    /** The player's own token on the live scene (one per seat). */
    batch: (body: SceneBatch) => request<SceneView>('/table/play/batch', { method: 'POST', body: json(body), headers }),
    party: () => request<PartyMember[]>('/table/play/party', { headers }),
    rules: () => request<TableRules>('/table/play/rules', { headers }),
    reroll: (messageId: number) => request<TableMessage>(`/table/play/rolls/${messageId}/reroll`, { method: 'POST', headers }),
    market: () => request<PlayerMarket | undefined>('/table/play/market', { headers }).then((m) => m ?? null),
    /** A Fixer's haggle before buying; the buy repeats the dice with the deal picked. */
    haggle: (listingId: number) => request<HaggleResult>('/table/play/market/haggle', { method: 'POST', body: json({ listingId }), headers }),
    /** Lawman Backup on the player's own Turn. */
    backup: () => request<PlayerEncounter>('/table/play/backup', { method: 'POST', headers }),
    buy: (listingId: number, quantity: number, haggle?: { buyerRolls: number[]; sellerRolls: number[]; dealId: string | null }) =>
      request<TableMarketBuyResult>('/table/play/market/buy', { method: 'POST', body: json({ listingId, quantity, ...haggle }), headers }),
    /** An attack with the seat's own character, on its Turn. */
    attack: (body: QuickAttack) => request<QuickAttackResult>('/table/play/attack', { method: 'POST', body: json(body), headers }),
    rerollAttack: (seq: number) => request<QuickAttackResult>('/table/play/attack/reroll', { method: 'POST', body: json({ seq }), headers }),
    /** The target's player answers a pending shot: dodge (roll Evasion) or not. */
    cyber: (slug: string, targets?: string[]) => request<PlayerEncounter>('/table/play/cyber', { method: 'POST', body: json({ slug, targets }), headers }),
    cyberUse: (slug: string) => request<PlayerEncounter>('/table/play/cyber/use', { method: 'POST', body: json({ slug }), headers }),
    defense: (dodge: boolean, move?: string) => request<PlayerEncounter>('/table/play/defense', { method: 'POST', body: json({ dodge, move }), headers }),
    /** The attacker's player rolls the pending Critical Injury. */
    critical: () => request<PlayerEncounter>('/table/play/critical', { method: 'POST', headers }),
    /** Reloads one of the seat's character's weapons (on its Turn when it is in the fight). */
    reload: (weapon: string, magazine?: string | null) => request<{ encounter: PlayerEncounter | null; character: PlayerCharacter | null }>
        ('/table/play/reload', { method: 'POST', body: json({ weapon, magazine: magazine ?? null }), headers }),
    /** Switches a mode that stays on the weapon (an Action on its Turn when it is in the fight). */
    switchMode: (weapon: string, mode: string) => request<{ encounter: PlayerEncounter | null; character: PlayerCharacter | null }>
        ('/table/play/mode', { method: 'POST', body: json({ weapon, mode }), headers }),
    /** The player's own sheet, exported on their PC, for a seat without a character. */
    importCharacter: (file: unknown) => request<PlayerSeat>('/table/play/character/import', { method: 'POST', body: json(file), headers }),
    /** A player's image for the map (up to 2 MB, shrunk by prepareImage). */
    uploadMedia: async (file: File): Promise<MediaInfo> => {
      const form = new FormData();
      form.append('file', file);
      const response = await fetch(`${API_BASE}/table/play/media`, { method: 'POST', body: form, headers: { 'Accept-Language': locale, ...headers } });
      if (!response.ok) {
        let problem = { title: t(`Erro ${response.status}`, `Error ${response.status}`) } as { title?: string; errors?: Record<string, string[]> };
        try { problem = await response.json(); } catch { /* non-JSON */ }
        throw new ApiError(response.status, problem);
      }
      return response.json() as Promise<MediaInfo>;
    },
    addImage: (input: ImageInput) => request<SceneView>('/table/play/images', { method: 'POST', body: json(input), headers }),
    updateImage: (id: string, input: ImageInput) => request<SceneView>(`/table/play/images/${encodeURIComponent(id)}`, { method: 'PUT', body: json(input), headers }),
    orderImage: (id: string, above: string | null) =>
      request<SceneView>(`/table/play/images/${encodeURIComponent(id)}/order`, { method: 'POST', body: json({ above }), headers }),
    removeImage: (id: string) => request<SceneView>(`/table/play/images/${encodeURIComponent(id)}`, { method: 'DELETE', headers }),
    /** Picks a thrown weapon of the seat's character up (on its Turn). */
    pickUp: (weapon: string) => request<PlayerEncounter>('/table/play/pick-up', { method: 'POST', body: json({ weapon }), headers }),
    /** Clears a jammed weapon of the seat's character (an Action on its Turn). */
    unjam: (weapon: string) => request<PlayerEncounter>('/table/play/unjam', { method: 'POST', body: json({ weapon }), headers }),
    /** The player's own dice color (null: the seat's color). */
    setDiceColor: (color: string | null) => request<PlayerSeat>('/table/play/dice-color', { method: 'PUT', body: json({ color }), headers }),
    /** Ends the seat's own Turn in the live scene's fight. */
    endTurn: () => request<PlayerEncounter>('/table/play/end-turn', { method: 'POST', headers }),
    armor: (location: ArmorLocation, delta: number) => request<PlayerCharacter>('/table/play/armor', { method: 'POST', body: json({ location, delta }), headers }),
    placeToken: (x: number, y: number) => request<SceneView>('/table/play/my-token', { method: 'POST', body: json({ x, y }), headers }),
    addTemplate: (tpl: TemplateInput) => request<SceneView>('/table/play/templates', { method: 'POST', body: json(tpl), headers }),
    updateTemplate: (templateId: string, tpl: TemplateInput) =>
      request<SceneView>(`/table/play/templates/${encodeURIComponent(templateId)}`, { method: 'PUT', body: json(tpl), headers }),
    removeTemplate: (templateId: string) =>
      request<SceneView>(`/table/play/templates/${encodeURIComponent(templateId)}`, { method: 'DELETE', headers }),
  };
}

export type PlayerApi = ReturnType<typeof playerApi>;

export const tableKeys = {
  sessions: ['table', 'sessions'] as const,
  scenes: ['table', 'scenes'] as const,
  scene: (id: number) => ['table', 'scene', id] as const,
  seats: ['table', 'seats'] as const,
  online: ['table', 'online'] as const,
  messages: ['table', 'messages'] as const,
  tunnel: ['table', 'tunnel'] as const,
  rules: ['table', 'rules'] as const,
  lobby: ['table', 'lobby'] as const,
  lobbyStatus: ['table', 'lobby-status'] as const,
  player: (seat: string) => ['table', 'player', seat] as const,
  playerEncounter: (seat: string) => ['table', 'player', seat, 'encounter'] as const,
  playerCharacter: (seat: string) => ['table', 'player', seat, 'character'] as const,
  playerSheet: (seat: string) => ['table', 'player', seat, 'sheet'] as const,
  party: (sceneId: number) => ['table', 'party', sceneId] as const,
  playerParty: (seat: string) => ['table', 'player', seat, 'party'] as const,
  playerMessages: (seat: string) => ['table', 'player', seat, 'messages'] as const,
  market: ['table', 'market'] as const,
  playerMarket: (seat: string) => ['table', 'player', seat, 'market'] as const,
};
