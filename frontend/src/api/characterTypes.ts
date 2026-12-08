import type { PortraitFocus } from '../lib/portraitFocus';
// Types of the player-character API (Application/Characters). Derived values always come from the server report.
import type { ArmorSlot, RuleFact } from './types';

export type CreationMethod = 'Streetrat' | 'Edgerunner' | 'CompletePackage';
export type CharacterStatus = 'Creating' | 'Complete' | 'NeedsAttention';
export type CharacterEventKind = 'Ledger' | 'Humanity' | 'Combat' | 'Injury' | 'Progression' | 'Edit' | 'Role';
export type ItemState = 'Carried' | 'Equipped' | 'Stored';
export type ItemOrigin = 'Starting' | 'Purchase' | 'Manual' | 'Loot' | 'Trade' | 'Gift';
export type BudgetPool = 'Balance' | 'CreationGear' | 'CreationFashion';
export type InjuryLocation = 'Body' | 'Head';
export type InjuryStatus = 'Active' | 'QuickFixed' | 'Healed';
export type ModifierTarget = 'Stat' | 'Skill' | 'AllActions';
export type WoundState = 'Unhurt' | 'Lightly' | 'Seriously' | 'Mortally';
export type FireMode = 'Single' | 'Autofire' | 'Suppressive';
export type IssueSeverity = 'Error' | 'Warning' | 'Info';
export type RelationshipKind = 'Friend' | 'Enemy' | 'Ally' | 'Lover' | 'Contact';
export type PaymentStatus = 'Paid' | 'Pending' | 'Overdue' | 'NotApplicable';
export type Caliber = string;

// sheet (stored source data)

export interface CharacterIdentity {
  name: string;
  handle?: string | null;
  pronouns?: string | null;
  age?: number | null;
  concept?: string | null;
  nativeLanguage?: string | null;
  home: string;
  reputation: number;
  /** How the uploaded portrait is framed; null is centered at full size. */
  portraitFocus?: PortraitFocus | null;
}

export interface CharacterRole {
  role: string;
  rank: number;
  ipInvested: number;
  acquiredAt?: string | null;
  notes?: string | null;
  /** How the ability's Rank is divided, by the keys of the rules. */
  split?: Record<string, number>;
}

export interface CampaignOverrides {
  statPoints?: number | null;
  statMin?: number | null;
  statMax?: number | null;
  skillPoints?: number | null;
  skillMax?: number | null;
  gearBudget?: number | null;
  fashionBudget?: number | null;
  note?: string | null;
}

export interface CreationState {
  method: CreationMethod;
  finalized: boolean;
  finalizedAt?: string | null;
  templateRow?: number | null;
  statRolls: Record<string, number>;
  startingChoices: Record<string, number>;
  skillChoices: Record<string, string>;
  overrides: CampaignOverrides;
}

export interface StatModifier {
  id: string;
  target: ModifierTarget;
  key: string;
  value: number;
  source: string;
  active: boolean;
}

export interface WeaponState {
  loadedRounds: number;
  loadedAmmoItemId?: number | null;
  attachments: string[];
}

export interface InventoryEntry {
  instanceId: string;
  itemId: number;
  quantity: number;
  state: ItemState;
  worn?: ArmorSlot | null;
  currentSp?: number | null;
  currentHp?: number | null;
  caliber?: Caliber | null;
  rounds?: number | null;
  weapon?: WeaponState | null;
  /** Cyberware options held by a worn host (Smart Glasses, Battleglove...). */
  wearable?: { options: string[]; side?: 'Left' | 'Right' | null } | null;
  origin: ItemOrigin;
  paidFrom: BudgetPool;
  pricePaid?: number | null;
  notes?: string | null;
}

export interface CharacterCyberware {
  instanceId: string;
  itemId: number;
  parentInstanceId?: string | null;
  side?: 'Left' | 'Right' | null;
  meatLimb: boolean;
  humanityLossApplied: number;
  humanityLossRolled: boolean;
  currentSp?: number | null;
  origin: ItemOrigin;
  paidFrom: BudgetPool;
  pricePaid?: number | null;
  installedAt?: string | null;
}

export interface CombatState {
  currentHp?: number | null;
  deathSavePenalty: number;
  stabilized: boolean;
  luckSpent: number;
  conditions: string[];
}

export interface CriticalInjuryRecord {
  id: string;
  name: string;
  location: InjuryLocation;
  status: InjuryStatus;
  detail?: string | null;
  receivedAt: string;
  combatEventId?: number | null;
  quickFixedAt?: string | null;
  quickFixNote?: string | null;
  treatmentNote?: string | null;
  resolvedAt?: string | null;
}

export interface Relationship {
  id: string;
  kind: RelationshipKind;
  name: string;
  relation?: string | null;
  description?: string | null;
  history?: string | null;
  cause?: string | null;
  wronged?: string | null;
  resources?: string | null;
  intent?: string | null;
  outcome?: string | null;
  notes?: string | null;
}

export interface LifepathState {
  culturalRegion?: string | null;
  answers: Record<string, string>;
  relationships: Relationship[];
  background?: string | null;
}

export interface StyleState {
  clothingStyle?: string | null;
  hairstyle?: string | null;
  affectation?: string | null;
  appearance?: string | null;
  notes?: string | null;
  outfitItems: string[];
}

export interface HousingState {
  housingId?: string | null;
  location?: string | null;
  lifestyleId?: string | null;
  rentOverride?: number | null;
  paidUntil?: string | null;
  notes?: string | null;
}

export interface CharacterSheet {
  identity: CharacterIdentity;
  roles: CharacterRole[];
  creation: CreationState;
  stats: Record<string, number>;
  modifiers: StatModifier[];
  skills: Record<string, number>;
  inventory: InventoryEntry[];
  cyberware: CharacterCyberware[];
  combat: CombatState;
  injuries: CriticalInjuryRecord[];
  humanity: { lost: number; recovered: number };
  lifepath: LifepathState;
  roleLifepath: Record<string, Record<string, string>>;
  style: StyleState;
  housing: HousingState;
  wallet: { balance: number };
  progress: { ip: number; ipEarned: number };
  roleData: Record<string, unknown>;
  /** Effects running on the campaign clock (Stim, Antibiotic...). */
  effects?: TimedEffect[];
  /** "once a day" uses: key -> campaign second when available again. */
  cooldowns?: Record<string, number>;
  /** Garage entries; the Vehicles tab reads report.garage. */
  vehicles?: { id: string; itemId: number; origin: VehicleOrigin }[];
  notes?: string | null;
}

// report (derived on the server)

export interface ValuePart { label: string; value: number }
export interface StatLine { key: string; base: number; effective: number; parts: ValuePart[] }

export interface HealthReport {
  maxHp: number;
  currentHp: number;
  seriouslyWoundedThreshold: number;
  woundState: WoundState;
  woundActionPenalty: number;
  woundMovePenalty: number;
  stabilizationDv: number | null;
  bodyForDerived: number;
  bodySource: string | null;
  deathSave: number;
  baseDeathSavePenalty: number;
  deathSavePenalty: number;
  mustRollDeathSave: boolean;
  /** The shield in hand (Bulletproof Shield or Popup Shield). */
  shieldHp?: number | null;
  shieldHpMax?: number | null;
  shieldName?: string | null;
  shieldInstanceId?: string | null;
}

export interface HumanityReport {
  empBase: number;
  max: number;
  current: number;
  lost: number;
  recovered: number;
  therapyCap: number;
  piecesLoweringCap: number;
  borgwareLoweringCap: number;
  empEffective: number;
  cyberpsychosis: boolean;
  /** Sum of the changes by hand. */
  adjustment: number;
}

export interface ArmorLocationReport {
  location: ArmorSlot;
  sp: number;
  maxSp: number | null;
  instanceId: string | null;
  name: string | null;
  fromCyberware: boolean;
}

export interface ArmorReport {
  head: ArmorLocationReport;
  body: ArmorLocationReport;
  penalty: { ref: number; dex: number; move: number };
  penaltySource: string | null;
}

export interface CharacterSkillLine {
  key: string;
  skillId: string;
  name: string;
  namePt: string | null;
  specialization: string | null;
  stat: string;
  category: string;
  level: number;
  statValue: number;
  modifier: number;
  base: number;
  actionPenalty: number;
  total: number;
  doubleCost: boolean;
  combat: boolean;
  basic: boolean;
  roleSkill: boolean;
  page: number;
  ipToRaise: number | null;
  /** What makes up the modifier: temporary modifiers and cyberware bonuses. */
  modifierParts: ValuePart[];
  /** Cyberware bonuses that only apply in a situation (not in the base). */
  situational: string[];
  /** The same implant bonuses as numbers, ticked before a roll. */
  situationalParts?: { label: string; value: number }[] | null;
}

/** What an installed piece of cyberware does to the sheet. */
export interface CyberEffectLine { item: string; description: string; source: string }

export interface RoleLine { role: string; rank: number; ability: string; abilityPage: number; current: boolean; ipInvested: number; ipToRaise: number | null }

export interface ActiveInjuryLine { id: string; name: string; location: InjuryLocation; status: InjuryStatus; effect: string | null; raisesDeathSave: boolean }

export interface InventoryLine {
  instanceId: string;
  itemId: number;
  name: string;
  slug: string;
  category: string;
  quantity: number;
  state: ItemState;
  worn: ArmorSlot | null;
  caliber: Caliber | null;
  rounds: number | null;
  sp: number | null;
  currentSp: number | null;
  shieldHp: number | null;
  shieldHpMax: number | null;
  unitPrice: number | null;
  pricePaid: number | null;
  origin: ItemOrigin;
  paidFrom: BudgetPool;
  fashion: boolean;
  notes: string | null;
  /** Weapons only: the copy's quality. */
  quality?: WeaponQuality | null;
  /** Clothing only: where it is worn. */
  clothingSlot?: ClothingSlot | null;
  /** A Skill Chip bought for this skill. */
  skillKey?: string | null;
}

/** Skill Chip (CP:R p.358): the skill is picked on purchase; (x2) skills cost more. */
export interface SkillChipRule { slug: string; level: number; price: number; priceDoubleCost: number }

export type ClothingSlot = 'Top' | 'Bottom' | 'Jacket' | 'Footwear' | 'Jewelry' | 'Eyewear' | 'Headwear' | 'FullOutfit';

/** Weapon quality (CP:R p.344): Excellent +1 to attacks, Poor jams on a natural 1. */
export type WeaponQuality = 'Poor' | 'Standard' | 'Excellent';

export interface WeaponLine {
  instanceId: string;
  itemId: number;
  name: string;
  class: string;
  skillId: string | null;
  skillName: string | null;
  skillTotal: number;
  damage: string | null;
  rof: number | null;
  magazine: number | null;
  loadedRounds: number;
  loadedAmmoItemId: number | null;
  loadedAmmo: string | null;
  autofireMultiplier: number | null;
  autofireTotal: number | null;
  calibers: Caliber[];
  exotic: boolean;
  attachmentSlots: number;
  attachments: string[];
  equipped: boolean;
  /** The copy's quality (its own, else the catalog's). */
  quality: WeaponQuality;
  jammed?: boolean;
  /** Excellent quality, a working Smartgun: what adds to the skill on attacks. */
  attackBonuses?: { label: string; value: number }[] | null;
  /** Skill total plus the bonuses. */
  attackTotal?: number;
  /** weapon-rules.json: the mode switched on (null = the first one) and the modes that stay on the weapon. */
  mode?: string | null;
  switchModes?: { id: string; label: string; switch: string }[] | null;
  /** An implant that attacks (Wolvers, Vampyres, Popup Shotgun...). */
  cyberware?: boolean;
  /** The implant's capacity in the book, counted by hand. */
  shots?: number | null;
  /** Extra magazines: Tommyknocker shells, Crowd Buster battery... */
  extraMagazines?: { id: string; label: string; rounds: number; capacity: number; refill: boolean }[] | null;
  /** Destroyed beyond repair (a GunMart Special's natural 1...). */
  destroyed?: boolean;
  /** Inside a Popup Melee / Ranged Weapon (its name): always at hand. */
  hostedIn?: string | null;
  /** On a vehicle's Heavy Weapon Mount (the vehicle's name). */
  mountedOn?: string | null;
  /** Disposable: comes loaded and can't be reloaded. */
  noReload?: boolean;
}

export interface CyberLine {
  instanceId: string;
  itemId: number;
  name: string;
  slug: string;
  type: string | null;
  location: string | null;
  parentInstanceId: string | null;
  side: 'Left' | 'Right' | null;
  meatLimb: boolean;
  foundational: boolean;
  slotsProvided: number | null;
  slotsUsed: number;
  humanityLossApplied: number;
  humanityLossDice: string | null;
  currentSp: number | null;
  region: string;
  price: number;
  requirements: string | null;
  /** A glove worn over this arm makes the option inaccessible. */
  coveredBy?: string | null;
  /** Short effect text from the catalog, shown on hover. */
  effect?: string | null;
  /** Implant armor on the head (currentSp is the body); null = full. */
  currentSpHead?: number | null;
  /** Popup Melee (true) / Ranged (false) Weapon: the weapon inside and the inventory weapons that fit. */
  popupMelee?: boolean | null;
  hostedWeaponId?: string | null;
  popupCandidates?: string[] | null;
}

export type WearableAccepts = 'Cybereye' | 'Cyberarm' | 'Cyberaudio';

/** A worn item with Option Slots (Smart Glasses, Smart Lens, Battleglove, Smart Gloves, Smart Ears). */
export interface WearableLine {
  instanceId: string;
  itemId: number;
  name: string;
  accepts: WearableAccepts;
  slots: number;
  slotsUsed: number;
  cyberfingers: number;
  cyberfingersUsed: number;
  worn: boolean;
  side: 'Left' | 'Right' | null;
  coversArm: boolean;
  options: { instanceId: string; itemId: number; name: string; slots: number; finger: boolean }[];
  builtIn: string[];
  covered: string[];
  requirement: string | null;
  warnings: string[];
  source: string;
}

export interface CyberRegionReport {
  key: string;
  label: string;
  side: 'Left' | 'Right' | null;
  foundationInstanceId: string | null;
  foundationName: string | null;
  slotsTotal: number | null;
  slotsUsed: number;
  meatLimb: boolean;
  pieces: string[];
  source: string | null;
}

export interface PreviewPiece {
  instanceId: string;
  name: string;
  slug: string;
  price: number;
  humanityLoss: number;
  humanityLossDice: string | null;
  host: string | null;
  side: 'Left' | 'Right' | null;
  meatLimb: boolean;
  region: string;
}

export interface InstallPreview {
  canInstall: boolean;
  error: string | null;
  pieces: PreviewPiece[];
  price: number;
  pool: BudgetPool;
  available: number;
  availableAfter: number;
  humanityNow: number;
  humanityLossMin: number;
  humanityLossMax: number;
  humanityLossRolled: boolean;
  empNow: number;
  empAfterWorst: number;
  therapyCapAfter: number;
  textRequirements: string[];
  warnings: string[];
}

export interface InstallRequestBody {
  itemId?: number | null;
  fromInventory?: string | null;
  meatLimb?: boolean;
  hostInstanceId?: string | null;
  acknowledge?: boolean;
  pool?: BudgetPool | null;
  replacing?: string | null;
  side?: 'Left' | 'Right' | null;
  /** Skill Chip: the skill it is made for. */
  skillKey?: string | null;
}

export interface HousingReport {
  housingId: string | null;
  housing: string | null;
  lifestyleId: string | null;
  lifestyle: string | null;
  rent: number;
  rentFromTable: boolean;
  lifestyleCost: number;
  monthlyTotal: number;
  paidUntil: string | null;
  daysOverdue: number;
  status: PaymentStatus;
  source: string;
}

export interface CharacterReport {
  stats: StatLine[];
  health: HealthReport;
  humanity: HumanityReport;
  armor: ArmorReport;
  skills: CharacterSkillLine[];
  roles: RoleLine[];
  activeInjuries: ActiveInjuryLine[];
  actionPenalties: ValuePart[];
  actionPenalty: number;
  luck: number;
  luckAvailable: number;
  inventory: InventoryLine[];
  weapons: WeaponLine[];
  cyberware: CyberLine[];
  housing: HousingReport;
  regions: CyberRegionReport[];
  fullBodyConversion: boolean;
  cyberwareEffects: CyberEffectLine[];
  wearables: WearableLine[];
  /** Vehicles tab (vehicle-rules.json). */
  garage?: GarageReport | null;
}

/** Family = lent by the Nomad's Family through Moto (can't be sold); Owned = bought or given; Crew = the HQ Garage car. */
export type VehicleOrigin = 'Family' | 'Owned' | 'Crew';
export type VehicleUpgradeOrigin = 'Included' | 'Moto' | 'Bought' | 'Tech' | 'Gift';
export type VehicleAcquisition = 'Moto' | 'Buy' | 'Crew' | 'Gift';
export type UpgradeMode = 'Moto' | 'Buy' | 'Tech' | 'Gift';

export interface VehicleUpgradeLine {
  id: string | null; itemId: number; slug: string; name: string; origin: VehicleUpgradeOrigin; pricePaid: number | null; pickedAtRank: number | null;
  /** Moto Rank of the upgrade and its catalog effect (canonical PT, through tv). */
  motoRank?: number | null; effect?: string | null;
}
/** Onboard weapon fired by the driver (or a passenger) with their Action (CP:R p.163-164). */
export interface VehicleWeaponLine { upgrade: string; weaponItemId: number | null; weapon: string; damage: string | null; rof: number | null; magazine: number | null; operator: string; note: string | null }
export interface VehicleMountLine { index: number; weaponInstanceId: string | null; weaponName: string | null }
/** blocker = why it can't go on at all; motoReason = why not through Moto. */
export interface UpgradeChoice {
  itemId: number; slug: string; name: string; motoRank: number | null; buyPrice: number; techPrice: number; techDv: number;
  moto: boolean; buy: boolean; tech: boolean; blocker: string | null; motoReason: string | null; count: number; invented: boolean;
  freeWeapons: { itemId: number; name: string }[]; source: string | null;
}
/** Interface RED 5 upkeep: covered = the Lifestyle pays for it; else a Vehicle Tech check at dv. */
export interface VehicleUpkeep { value: number; exempt: boolean; covered: boolean; dv: number | null; time: string | null; lifestyle: string | null }
export interface VehicleLine {
  id: string; itemId: number; slug: string; name: string; catalogName: string; origin: VehicleOrigin; class: string; classLabel: string;
  sdpMax: number; sdp: number; sp: number; seats: number; move: number | null; mph: number | null; rooms: number | null;
  glassMax: number; glass: number; out: boolean; inShopUntil: string | null; destroyed: boolean; damaged: boolean;
  pickedAtRank: number | null; price: number | null; source: string | null;
  upgrades: VehicleUpgradeLine[]; weapons: VehicleWeaponLine[]; mounts: VehicleMountLine[];
  mountCandidates: { instanceId: string; name: string }[]; upgradeOptions: UpgradeChoice[]; traits: string[];
  upkeep: VehicleUpkeep; warnings: string[]; lastMaintenance: string | null; notes: string | null;
  /** VehicleType (catalog art), Nomad Access, the player's picture and round token. */
  type: string; motoRank: number | null; imageUrl: string | null; tokenUrl: string | null;
}
export interface VehicleChoice {
  itemId: number; slug: string; name: string; classLabel: string; motoRank: number | null; price: number | null;
  sdp: number | null; move: number | null; seats: number | null; sp: number | null; canPick: boolean; reason: string | null; source: string | null;
  /** VehicleType; stock = a core Family Motorpool vehicle (the others come by Nomad Access). */
  type: string; stock: boolean;
}
export interface MotoPickLine { kind: 'vehicle' | 'upgrade'; name: string; vehicleId: string; vehicleName: string; rank: number | null }
export interface GarageReport {
  nomad: boolean; motoRank: number; picksUsed: number; picksFree: number; allOut: boolean;
  vehicles: VehicleLine[]; catalog: VehicleChoice[]; warnings: string[]; picks: MotoPickLine[];
}
export interface VehicleRules {
  motoNote: string; motoSource: string; oneOutNote: string | null; allOutRank: number; rank10UpgradePrice: number;
  familyRepairFee: number; familyRepairDays: number; familyRepairSource: string; tiers: { min: number; max: number; vehicles: string[] }[];
  marketRank1: number; marketOther: number; marketSource: string;
  repairNote: string; repairSource: string; repairLevels: { id: string; label: string; dv: number; time: string }[];
  techNote: string; techSource: string; techTime: string; techDv: number;
  maintenanceNote: string; maintenanceSource: string; malfunctions: { roll: number; text: string }[];
  hqGarageNote: string; hqGarageSource: string; hqGarageItemId: number | null;
}

export interface CharacterIssue {
  code: string;
  severity: IssueSeverity;
  message: string;
  suggestion: string | null;
  source: string | null;
  field: string | null;
}

export interface CreationBudget { used: number; total: number; source: string; campaignVariant: boolean; remaining: number; exceeded: boolean }

export interface CharacterValidationReport {
  status: CharacterStatus;
  canFinalize: boolean;
  stats: CreationBudget | null;
  skills: CreationBudget | null;
  gear: CreationBudget | null;
  fashion: CreationBudget | null;
  issues: CharacterIssue[];
  errorCount: number;
  warningCount: number;
}

export interface CharacterDetail {
  id: number;
  version: number;
  status: CharacterStatus;
  hasPortrait: boolean;
  createdAt: string;
  updatedAt: string;
  sheet: CharacterSheet;
  report: CharacterReport;
  validation: CharacterValidationReport;
  notices: string[];
}

/** How an import treats a file whose uid this install already has. */
export type ImportMode = 'new' | 'update';

/** A sheet found by its uid (GET /characters/by-uid). */
export interface CharacterMatch {
  id: number;
  name: string;
  handle: string | null;
  updatedAt: string;
}

export interface CharacterSummary {
  id: number;
  name: string;
  handle: string | null;
  role: string | null;
  roleRank: number | null;
  method: CreationMethod;
  status: CharacterStatus;
  errorCount: number;
  warningCount: number;
  maxHp: number;
  currentHp: number;
  humanity: number;
  humanityMax: number;
  balance: number;
  hasPortrait: boolean;
  createdAt: string;
  updatedAt: string;
  portraitFocus?: PortraitFocus | null;
}

export interface CharacterEvent {
  id: number;
  kind: CharacterEventKind;
  action: string;
  amount: number | null;
  before: string | null;
  after: string | null;
  description: string;
  isManual: boolean;
  createdAt: string;
  /** An IP spend on a skill or a Role Rank that is still its latest step: it can be undone. */
  canUndo: boolean;
  /** An IP spend whose IP came back. */
  undone: boolean;
}

// rules

export interface StartingItem {
  slug: string; itemId: number | null; name: string; qty: number;
  caliber: Caliber | null; rounds: number | null; worn: ArmorSlot | null;
  meatArm: boolean
}
export interface StartingOption { index: number; label: string; items: StartingItem[] }
export interface StartingGroup { index: number; options: StartingOption[] }
export interface StartingSection { key: string; label: string; source: string; humanityLoss: number | null; groups: StartingGroup[] }
export interface LifepathQuestion { id: string; label: string; labelPt: string; dice: string; options: string[]; showIfQuestion: string | null; showIfValue: string | null }

export interface RoleRules {
  id: string;
  ability: string;
  abilityPage: number;
  statTable: number[][];
  statTableSource: string;
  skills: Record<string, number>;
  skillsSource: string;
  choiceSkills: string[];
  starting: StartingSection[];
  lifepath: LifepathQuestion[];
  lifepathSource: string;
  abilityInfo: RoleAbilityInfo;
}

/** Role Ability explained for the player, summarized from the book pages in `source`. */
export interface RoleAbilityInfo { name: string; source: string; summary: string; points: string[]; split?: RoleSplitRule | null }

/** How a Role Ability's Rank is divided (Tech specialties, Solo Combat Awareness). */
export interface RoleSplitRule {
  source: string;
  keys: { id: string; label: string; labelPt: string | null }[];
  /** "rank" or "2xrank": the total to divide. */
  max: string;
  /** "rank": no part above the Rank. */
  perKeyMax: string | null;
  /** The only values some parts take (Fumble Recovery: 0 or 4). */
  allowed: Record<string, number[]>;
  /** Fixed cap per part (Medicine: 5 each). */
  keyMax?: Record<string, number>;
}

export interface CreationMethodRules {
  method: CreationMethod;
  label: string;
  summary: string;
  source: string;
  statPoints: number | null;
  statMin: number | null;
  statMax: number | null;
  skillPoints: number | null;
  skillMin: number | null;
  skillMax: number | null;
  gearBudget: number | null;
  fashionBudget: number | null;
  startingCash: number | null;
  statPresets: { label: string; points: number }[];
}

export interface SkillRule {
  id: string;
  name: string;
  namePt: string | null;
  stat: string;
  category: string;
  combat: boolean;
  doubleCost: boolean;
  specialized: boolean;
  page: number;
}

export interface CriticalInjuryRule {
  location: InjuryLocation;
  roll: number;
  name: string;
  effect: string;
  quickFix: string | null;
  treatment: string;
  deathSave: boolean;
  quickFixHeals: boolean;
  /** Hospital tier it needs (CP:R p.225): the lowest DV of its Treatment. */
  treatmentDv?: number;
}

export interface CharacterRules {
  about: string;
  books: Record<string, string>;
  statOrder: string[];
  methods: CreationMethodRules[];
  roles: RoleRules[];
  skills: SkillRule[];
  basicSkills: string[];
  originLanguageLevel: number;
  culturalOrigins: { region: string; languages: string[] }[];
  homes: string[];
  lifepathTables: { id: string; label: string; labelPt: string; dice: string; page: number; options: string[] }[];
  relations: {
    friendRelationship: string[]; enemyWho: string[]; enemyCause: string[]; enemyResources: string[];
    enemyRevenge: string[]; loveOutcome: string[]; source: string;
  };
  criticalInjuries: CriticalInjuryRule[];
  lifestyles: { id: string; label: string; value: number }[];
  housing: { id: string; label: string; rent: number | null; buy: number | null; corporate: boolean }[];
  facts: RuleFact[];
  cyberware: {
    meatArmOptions: string[];
    meatLegOptions: string[];
    anyLimbOptions: string[];
    coverings: string[];
    therapies: { id: string; label: string; cost: number; recovery: string; dv: number; materials: number; source: string }[];
    therapyPayments: string[];
    therapySource: string;
    skillChip?: SkillChipRule | null;
  };
  /** Martial Arts forms and their Special Moves (server rules). */
  martialArts: MartialArtForm[];
  sharedMoves: SpecialMove[];
  vehicles?: VehicleRules | null;
  /** Hospital prices by the highest Treatment DV of the visit (CP:R p.225). */
  hospital?: { tiers: { dv: number; price: number }[]; source: string } | null;
  /** A week of side work by Role (CP:R p.381-385). */
  hustle?: HustleRules | null;
  /** Role Abilities with mechanics and the campaign clock (CP:R p.126, 144-162). */
  roleAbilities?: RoleAbilityRules | null;
}

export interface TimedEffect { id: string; kind: string; label: string; source: string | null; startedAt: number; expiresAt: number; note: string | null; from: string | null }
export interface GameClock { seconds: number; day: number; time: string }

interface Band { min: number; max: number }
export interface RockerBand extends Band { venue: string; single: string; small: string; huge: string; hugeImpossible: boolean }
export interface MediaBand extends Band { believability: number; access: string; audience: string; impact: string }
export interface FixerBand extends Band { reach: string; cultures: number; languages: number; contacts: string; reachText: string; haggle: string; grease: string }
export interface BackupTier extends Band { name: string; count: number; combatNumber: number; sp: number; hp: number; moveBody: number; weapons: string[]; text: string }
export interface TeamJob { id: string; label: string; cover: string | null; job: string | null; stats: Record<string, number>[]; skills: Record<string, string[]>; cyberware: string[]; gear: string[]; weapons: string[]; sp: number; source: string }
export interface Pharmaceutical { id: string; name: string; effect: string; duration: number | null; cooldown: number | null }
interface RuledValue<T> { value: T; source?: string | null }
export interface RoleAbilityRules {
  clock: { roundSeconds: RuledValue<number> };
  rockerboy: { source: string; dvs: Record<string, number>; favorLockDays: RuledValue<number>; note: string | null; bands: RockerBand[] };
  media: { source: string; rumorChecksPerWeek: RuledValue<number>; rumors: { id: string; label: string; passive: number; active: number; text: string }[]; evidence: { easy: number; many: number; manyOver: number; source: string }; bands: MediaBand[] };
  exec: {
    source: string; suit: { rank: number; slugs: string[]; source: string }; housing: { rank: number; options: string[]; source: string }[];
    traumaTeam: { rank: number; plan: string; source: string }[]; teamSlots: { rank: number; count: number }[]; replacementFee: RuledValue<number>;
    loyaltyCap: RuledValue<number>; startingLoyalty: RuledValue<string>; armorRule: string | null; gains: LoyaltyChange[]; losses: LoyaltyChange[]; noGainLoss: RuledValue<number>; jobs: TeamJob[];
  };
  lawman: { source: string; note: string | null; initiativeRef: RuledValue<number>; tiers: BackupTier[] };
  fixer: { source: string; nightMarket: { rank: number; midnightRank: number; days: number; source: string }; bands: FixerBand[] };
  medtech: { source: string; synthesis: { dv: number; cost: number; hours: number; source: string }; surgeryPerPoint: number; pharmaceuticals: Pharmaceutical[]; doseNote: string | null; cryosystem: { level: number; benefit: string }[]; naturalHealing: RuledValue<string> };
  netrunner: { source: string; netActions: (Band & { actions: number })[]; abilities: { id: string; name: string; text: string }[] };
}
export interface LoyaltyChange { id: string; label: string; value: number }

/** What each Role keeps in sheet.roleData. */
export interface FanGroup { id: string; name: string; size: 'single' | 'small' | 'huge'; notes: string | null; at: number }
export interface RockerboyData { fans: FanGroup[]; locks: { fanId: string; favor: string; until: number }[] }
export interface MediaData { rumors: { id: string; tier: string; text: string; at: number; active: boolean }[]; stories: { id: string; title: string; topic: string; chance: number; roll: number; believed: boolean; evidence: number; at: number }[]; rumorChecks: number[] }
export interface TeamMember { id: string; job: string; name: string; cover: string | null; roll: number; stats: Record<string, number>; skills: Record<string, number>; cyberware: string[]; gear: string[]; loyalty: number; gainedThisSession: boolean; hp: number | null; lost: boolean; notes: string | null }
export interface ExecData { suitGiven: boolean; team: TeamMember[] }
export interface FixerData { contacts: { id: string; name: string; who: string | null; notes: string | null }[]; cultures: string[]; languages: string[]; lastNightMarketAt: number | null }
export interface MedtechData { known: string[]; doses: Record<string, number> }

export interface RoleRollResult { label: string; roll: number; bonus: number; total: number; dv: number | null; success: boolean; text: string; secret: boolean }
export interface RoleActionResponse { character: CharacterDetail; result: RoleRollResult | null }

export interface HustleRow { roll: number; text: string; pay: number[] }
export interface HustleTable { role: string; source: string; rows: HustleRow[] }
/** bands: the Role Ability Rank ranges, one per pay column. */
export interface HustleRules { days: number; die: number; bands: { min: number; max: number }[]; note: string | null; roles: HustleTable[]; source: string }
export interface HustleResult { role: string; rank: number; roll: number; text: string; pay: number; source: string }
export interface HustleResponse { character: CharacterDetail; result: HustleResult }

/** kind: attack = one strike at the table; defense = an answer to an attack (Cut the Bullet); check = roll against dv. */
export interface SpecialMove { id: string; name: string; requirement: string; effect: string; kind: 'attack' | 'defense' | 'check'; dv: number | null }
export interface MartialArtForm { name: string; source: string; page: number; description: string; innate: boolean; moves: SpecialMove[] }

export interface StoreItem {
  id: number;
  slug: string;
  name: string;
  category: string;
  price: number | null;
  source: string | null;
  page: number | null;
  fashion: boolean;
  cyberware: boolean;
  calibers: Caliber[];
  perPack: number | null;
  summary: string | null;
  cyberType: string | null;
  bodyLocation: string | null;
  humanityLoss: number | null;
  humanityLossDice: string | null;
  foundational: boolean;
  requirements: string | null;
  /** Catalog description (book text or summary), shown when the item is opened. */
  description: string | null;
  /** Short effect text (cyberware), shown on hover. */
  effect?: string | null;
}

/** One page of the store. */
export interface StorePage { items: StoreItem[]; total: number; page: number; pageSize: number }

export interface CreateCharacterRequest {
  name: string;
  handle?: string | null;
  method: CreationMethod;
  role: string;
  nativeLanguage?: string | null;
  culturalRegion?: string | null;
  home?: string | null;
  overrides?: CampaignOverrides | null;
}
