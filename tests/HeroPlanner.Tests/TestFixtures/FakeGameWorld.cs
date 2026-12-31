using System;
using System.Collections.Generic;
using HeroPlanner.Core.Calculation;
using HeroPlanner.Core.Models;
using HeroPlanner.Core.Services;

namespace HeroPlanner.Tests.TestFixtures
{
    internal static class FakeGameWorld
    {
        public const string AttrVigor = "Vigor";
        public const string AttrControl = "Control";
        public const string AttrEndurance = "Endurance";
        public const string AttrCunning = "Cunning";
        public const string AttrSocial = "Social";
        public const string AttrIntelligence = "Intelligence";

        public const string SkillOneHanded = "OneHanded";
        public const string SkillTwoHanded = "TwoHanded";
        public const string SkillBow = "Bow";
        public const string SkillRiding = "Riding";
        public const string SkillAthletics = "Athletics";
        public const string SkillCrafting = "Crafting";
        public const string SkillScouting = "Scouting";
        public const string SkillLeadership = "Leadership";
        public const string SkillMedicine = "Medicine";
        public const string SkillCombinedArms = "CombinedArms";

        public const string PerkVigorousSmith = "VigorousSmith";
        public const string PerkStrongSmith = "StrongSmith";
        public const string PerkEnduringSmith = "EnduringSmith";
        public const string PerkWeaponMasterSmith = "WeaponMasterSmith";
        public const string PerkAthleticsStrong = "Strong";
        public const string PerkAthleticsSteady = "Steady";
        public const string PerkAthleticsDurable = "Durable";

        public static readonly int[] StandardThresholds =
        {
            25, 50, 75, 100, 125, 150, 175, 200, 225, 250, 275
        };

        public static string PerkA(string skillId, int tier)
        {
            return skillId + "_" + tier + "_A";
        }

        public static string PerkB(string skillId, int tier)
        {
            return skillId + "_" + tier + "_B";
        }

        public static string PerkSingle(string skillId, int tier)
        {
            return skillId + "_" + tier + "_Single";
        }

        public static string PerkCapstone(string skillId)
        {
            return skillId + "_275_Capstone";
        }

        public static GameCatalog CreateCatalog(DevelopmentRules rules = null)
        {
            var attributes = new[]
            {
                new AttributeDefinition(AttrVigor, "Vigor", "VIG", 0),
                new AttributeDefinition(AttrControl, "Control", "CTR", 1),
                new AttributeDefinition(AttrEndurance, "Endurance", "END", 2),
                new AttributeDefinition(AttrCunning, "Cunning", "CNG", 3),
                new AttributeDefinition(AttrSocial, "Social", "SOC", 4),
                new AttributeDefinition(AttrIntelligence, "Intelligence", "INT", 5)
            };

            var skills = new[]
            {
                new SkillDefinition(SkillOneHanded, "One Handed", new[] { AttrVigor }, 0),
                new SkillDefinition(SkillTwoHanded, "Two Handed", new[] { AttrVigor }, 1),
                new SkillDefinition(SkillBow, "Bow", new[] { AttrControl }, 2),
                new SkillDefinition(SkillRiding, "Riding", new[] { AttrEndurance }, 3),
                new SkillDefinition(SkillAthletics, "Athletics", new[] { AttrEndurance }, 4),
                new SkillDefinition(SkillCrafting, "Smithing", new[] { AttrEndurance }, 5),
                new SkillDefinition(SkillScouting, "Scouting", new[] { AttrCunning }, 6),
                new SkillDefinition(SkillLeadership, "Leadership", new[] { AttrSocial }, 7),
                new SkillDefinition(SkillMedicine, "Medicine", new[] { AttrIntelligence }, 8),
                new SkillDefinition(SkillCombinedArms, "Combined Arms", new[] { AttrVigor, AttrIntelligence }, 9)
            };

            var perks = new List<PerkDefinition>();
            for (int s = 0; s < skills.Length; s++)
            {
                string skillId = skills[s].Id;
                for (int t = 0; t < StandardThresholds.Length; t++)
                {
                    int tier = StandardThresholds[t];

                    if (tier == 275)
                    {
                        perks.Add(new PerkDefinition(
                            PerkCapstone(skillId),
                            skillId,
                            skillId + " Capstone 275",
                            tier,
                            alternativePerkId: null,
                            rowSlot: 0));
                        continue;
                    }

                    if (tier == 50 && (skillId == SkillOneHanded || skillId == SkillMedicine))
                    {
                        perks.Add(new PerkDefinition(
                            PerkSingle(skillId, tier),
                            skillId,
                            skillId + " Single 50",
                            tier,
                            alternativePerkId: null,
                            rowSlot: 0));
                        continue;
                    }

                    if (skillId == SkillCrafting && tier == 150)
                    {
                        perks.Add(new PerkDefinition(
                            PerkVigorousSmith,
                            skillId,
                            "Vigorous Smith",
                            tier,
                            PerkStrongSmith,
                            rowSlot: 0));
                        perks.Add(new PerkDefinition(
                            PerkStrongSmith,
                            skillId,
                            "Strong Smith",
                            tier,
                            PerkVigorousSmith,
                            rowSlot: 1));
                        continue;
                    }

                    if (skillId == SkillCrafting && tier == 175)
                    {
                        perks.Add(new PerkDefinition(
                            PerkEnduringSmith,
                            skillId,
                            "Enduring Smith",
                            tier,
                            PerkWeaponMasterSmith,
                            rowSlot: 0));
                        perks.Add(new PerkDefinition(
                            PerkWeaponMasterSmith,
                            skillId,
                            "Weapon Master Smith",
                            tier,
                            PerkEnduringSmith,
                            rowSlot: 1));
                        continue;
                    }

                    if (skillId == SkillAthletics && tier == 150)
                    {
                        perks.Add(new PerkDefinition(
                            PerkAthleticsStrong,
                            skillId,
                            "Strong",
                            tier,
                            PerkAthleticsSteady,
                            rowSlot: 0));
                        perks.Add(new PerkDefinition(
                            PerkAthleticsSteady,
                            skillId,
                            "Steady",
                            tier,
                            PerkAthleticsStrong,
                            rowSlot: 1));
                        continue;
                    }

                    if (skillId == SkillAthletics && tier == 175)
                    {
                        string altId = PerkB(SkillAthletics, tier);
                        perks.Add(new PerkDefinition(
                            PerkAthleticsDurable,
                            skillId,
                            "Durable",
                            tier,
                            altId,
                            rowSlot: 0));
                        perks.Add(new PerkDefinition(
                            altId,
                            skillId,
                            "Athletics 175 B",
                            tier,
                            PerkAthleticsDurable,
                            rowSlot: 1));
                        continue;
                    }

                    string idA = PerkA(skillId, tier);
                    string idB = PerkB(skillId, tier);
                    perks.Add(new PerkDefinition(idA, skillId, skillId + " " + tier + " A", tier, idB, rowSlot: 0));
                    perks.Add(new PerkDefinition(idB, skillId, skillId + " " + tier + " B", tier, idA, rowSlot: 1));
                }
            }

            var baseCatalog = new GameCatalog(attributes, skills, perks, rules);
            var bonusMap = GameCatalog.CreateStandardPermanentBonusMap(
                vigorAttributeId: AttrVigor,
                controlAttributeId: AttrControl,
                enduranceAttributeId: AttrEndurance,
                oneHandedSkillId: SkillOneHanded,
                twoHandedSkillId: SkillTwoHanded,
                vigorousSmithPerkId: PerkVigorousSmith,
                athleticsStrongPerkId: PerkAthleticsStrong,
                strongSmithPerkId: PerkStrongSmith,
                athleticsSteadyPerkId: PerkAthleticsSteady,
                enduringSmithPerkId: PerkEnduringSmith,
                athleticsDurablePerkId: PerkAthleticsDurable,
                weaponMasterSmithPerkId: PerkWeaponMasterSmith);

            return baseCatalog.WithPerkBonuses(bonusMap);
        }

        public static FakeHeroTarget CreateHero(
            GameCatalog catalog,
            ILearningRateEvaluator evaluator = null,
            string heroId = "hero_1",
            string heroName = "Test Hero",
            int level = 1,
            int unspentAttrPoints = 0,
            int unspentFocusPoints = 0)
        {
            return new FakeHeroTarget(
                catalog,
                evaluator ?? new DefaultLearningRateEvaluator(catalog),
                heroId,
                heroName,
                level,
                unspentAttrPoints,
                unspentFocusPoints);
        }
    }

    internal sealed class FakeHeroTarget : IHeroExecutionTarget
    {
        private readonly GameCatalog _catalog;
        private readonly ILearningRateEvaluator _evaluator;
        private readonly Dictionary<string, int> _attributes = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _focuses = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _skillValues = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly HashSet<string> _ownedPerks = new HashSet<string>(StringComparer.Ordinal);

        public FakeHeroTarget(
            GameCatalog catalog,
            ILearningRateEvaluator evaluator,
            string heroId = "hero_1",
            string heroName = "Test Hero",
            int level = 1,
            int unspentAttributePoints = 0,
            int unspentFocusPoints = 0)
        {
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _evaluator = evaluator ?? throw new ArgumentNullException(nameof(evaluator));
            HeroId = heroId ?? "hero_1";
            HeroName = heroName ?? "Test Hero";
            Level = level;
            UnspentAttributePoints = unspentAttributePoints;
            UnspentFocusPoints = unspentFocusPoints;

            for (int i = 0; i < catalog.Attributes.Count; i++)
            {
                _attributes[catalog.Attributes[i].Id] = 1;
            }

            for (int i = 0; i < catalog.Skills.Count; i++)
            {
                string skillId = catalog.Skills[i].Id;
                _focuses[skillId] = 0;
                _skillValues[skillId] = 0;
            }
        }

        public string HeroId { get; }

        public string HeroName { get; }

        public int Level { get; set; }

        public int UnspentAttributePoints { get; set; }

        public int UnspentFocusPoints { get; set; }

        public int Gold { get; set; }

        public Func<string, int> RequiredFocusPointsForSkill { get; set; }

        public Func<string, float> FocusFactorOverride { get; set; }

        // Fault injection hooks
        public bool FailAddAttribute { get; set; }

        public bool FailAddAttributeSilently { get; set; }

        public bool FailAddFocus { get; set; }

        public bool FailAddFocusSilently { get; set; }

        public bool FailAddPerk { get; set; }

        public bool FailAddPerkSilently { get; set; }

        public HashSet<string> ThrowOnClearSkills { get; } = new HashSet<string>(StringComparer.Ordinal);

        public Func<string, Exception> ThrowOnClearSkillFactory { get; set; }

        public int AddPerkCalls { get; private set; }

        public int AddAttributeCalls { get; private set; }

        public int AddFocusCalls { get; private set; }

        public List<string> ClearedSkills { get; } = new List<string>();

        public void SetAttribute(string attributeId, int value)
        {
            _attributes[attributeId] = value;
        }

        public void SetFocus(string skillId, int value)
        {
            _focuses[skillId] = value;
        }

        public void SetSkillValue(string skillId, int value)
        {
            _skillValues[skillId] = value;
        }

        public int GetAttribute(string attributeId)
        {
            return _attributes.TryGetValue(attributeId, out int val) ? val : 0;
        }

        public int GetFocus(string skillId)
        {
            return _focuses.TryGetValue(skillId, out int val) ? val : 0;
        }

        public int GetSkillValue(string skillId)
        {
            return _skillValues.TryGetValue(skillId, out int val) ? val : 0;
        }

        public bool HasPerk(string perkId)
        {
            return _ownedPerks.Contains(perkId);
        }

        /// <summary>
        /// Grants a perk directly in test setup (including its permanent bonus effects, matching live Bannerlord).
        /// </summary>
        public void GrantPerkDirectly(string perkId, bool applyPermanentBonuses = true)
        {
            var perk = _catalog.GetPerk(perkId);
            if (perk == null)
            {
                throw new ArgumentException("Unknown perk ID: " + perkId, nameof(perkId));
            }

            if (_ownedPerks.Add(perk.Id) && applyPermanentBonuses)
            {
                ApplyPermanentBonuses(perk);
            }
        }

        public HeroSnapshot GetSnapshot()
        {
            return new HeroSnapshot(
                HeroId,
                HeroName,
                Level,
                UnspentAttributePoints,
                UnspentFocusPoints,
                Gold,
                _attributes,
                _focuses,
                _skillValues,
                _ownedPerks,
                RequiredFocusPointsForSkill);
        }

        public float GetFocusFactor(string skillId)
        {
            if (FocusFactorOverride != null)
            {
                return FocusFactorOverride(skillId);
            }

            return _evaluator.CalculateLearningRate(
                _attributes,
                GetFocus(skillId),
                GetSkillValue(skillId),
                skillId);
        }

        public bool AddPerk(string perkId)
        {
            AddPerkCalls++;
            if (FailAddPerk)
            {
                return false;
            }

            if (FailAddPerkSilently)
            {
                return true;
            }

            var perk = _catalog.GetPerk(perkId);
            if (perk == null)
            {
                return false;
            }

            if (_ownedPerks.Contains(perk.Id))
            {
                return false;
            }

            if (perk.HasAlternative && _ownedPerks.Contains(perk.AlternativePerkId))
            {
                return false;
            }

            _ownedPerks.Add(perk.Id);
            ApplyPermanentBonuses(perk);
            return true;
        }

        public bool AddAttribute(string attributeId)
        {
            AddAttributeCalls++;
            if (FailAddAttribute)
            {
                return false;
            }

            if (FailAddAttributeSilently)
            {
                return true;
            }

            if (!_catalog.ContainsAttribute(attributeId))
            {
                return false;
            }

            int current = GetAttribute(attributeId);
            int maxAttr = _catalog.Rules.MaxAttribute;
            if (UnspentAttributePoints <= 0 || (maxAttr > 0 && current >= maxAttr))
            {
                return false;
            }

            UnspentAttributePoints--;
            _attributes[attributeId] = current + 1;
            return true;
        }

        public bool AddFocus(string skillId)
        {
            AddFocusCalls++;
            if (FailAddFocus)
            {
                return false;
            }

            if (FailAddFocusSilently)
            {
                return true;
            }

            if (!_catalog.ContainsSkill(skillId))
            {
                return false;
            }

            int required = RequiredFocusPointsForSkill != null ? RequiredFocusPointsForSkill(skillId) : 1;
            if (required <= 0)
            {
                required = 1;
            }

            int current = GetFocus(skillId);
            int maxFocus = _catalog.Rules.MaxFocusPerSkill;
            if (UnspentFocusPoints < required || (maxFocus > 0 && current >= maxFocus))
            {
                return false;
            }

            UnspentFocusPoints -= required;
            _focuses[skillId] = current + 1;
            return true;
        }

        public void ClearPerksForSkill(string skillId)
        {
            if (ThrowOnClearSkillFactory != null)
            {
                var ex = ThrowOnClearSkillFactory(skillId);
                if (ex != null)
                {
                    throw ex;
                }
            }

            if (ThrowOnClearSkills.Contains(skillId))
            {
                throw new InvalidOperationException("Simulated perk clear failure for skill " + skillId);
            }

            var skillPerks = _catalog.GetPerksForSkill(skillId);
            for (int i = 0; i < skillPerks.Count; i++)
            {
                var perk = skillPerks[i];
                if (!_ownedPerks.Remove(perk.Id))
                {
                    continue;
                }

                // Exact match to PerkHelper.ClearPermanentBonusesIfExists:
                // strip permanent bonuses (clamped >= 0), NEVER reduce skill level, NEVER refund points.
                for (int b = 0; b < perk.PermanentBonuses.Count; b++)
                {
                    var bonus = perk.PermanentBonuses[b];
                    if (bonus.Kind == PerkBonusKind.Attribute)
                    {
                        int cur = GetAttribute(bonus.TargetId);
                        _attributes[bonus.TargetId] = Math.Max(0, cur - bonus.Delta);
                    }
                    else if (bonus.Kind == PerkBonusKind.Focus)
                    {
                        int cur = GetFocus(bonus.TargetId);
                        _focuses[bonus.TargetId] = Math.Max(0, cur - bonus.Delta);
                    }
                }
            }

            ClearedSkills.Add(skillId);
        }

        private void ApplyPermanentBonuses(PerkDefinition perk)
        {
            // Exact match to PerkActivationHandlerCampaignBehavior.OnPerkOpened:
            // clamp to MaxAttribute / MaxFocusPerSkill without lowering an already higher value.
            for (int b = 0; b < perk.PermanentBonuses.Count; b++)
            {
                var bonus = perk.PermanentBonuses[b];
                if (bonus.Kind == PerkBonusKind.Attribute)
                {
                    int cur = GetAttribute(bonus.TargetId);
                    int next = cur + bonus.Delta;
                    if (_catalog.Rules.MaxAttribute > 0)
                    {
                        next = Math.Max(cur, Math.Min(next, _catalog.Rules.MaxAttribute));
                    }

                    _attributes[bonus.TargetId] = next;
                }
                else if (bonus.Kind == PerkBonusKind.Focus)
                {
                    int cur = GetFocus(bonus.TargetId);
                    int next = cur + bonus.Delta;
                    if (_catalog.Rules.MaxFocusPerSkill > 0)
                    {
                        next = Math.Max(cur, Math.Min(next, _catalog.Rules.MaxFocusPerSkill));
                    }

                    _focuses[bonus.TargetId] = next;
                }
            }
        }
    }

    internal sealed class FakeGoldService : IGoldTransferService
    {
        private readonly Dictionary<string, int> _balances = new Dictionary<string, int>(StringComparer.Ordinal);

        public List<GoldPaymentRecord> Payments { get; } = new List<GoldPaymentRecord>();

        public Func<string, int, Exception> ThrowOnPaymentFactory { get; set; }

        public int TotalPaidGold
        {
            get
            {
                int sum = 0;
                for (int i = 0; i < Payments.Count; i++)
                {
                    sum += Payments[i].Amount;
                }

                return sum;
            }
        }

        public void SetGold(string actorHeroId, int gold)
        {
            _balances[actorHeroId] = gold;
        }

        public int GetGold(string actorHeroId)
        {
            return !string.IsNullOrEmpty(actorHeroId) && _balances.TryGetValue(actorHeroId, out int gold) ? gold : 0;
        }

        public void PayToVoid(string actorHeroId, int amount)
        {
            if (ThrowOnPaymentFactory != null)
            {
                var ex = ThrowOnPaymentFactory(actorHeroId, amount);
                if (ex != null)
                {
                    throw ex;
                }
            }

            int current = GetGold(actorHeroId);
            _balances[actorHeroId] = current - amount;
            Payments.Add(new GoldPaymentRecord(actorHeroId, amount));
        }
    }

    internal sealed class GoldPaymentRecord
    {
        public GoldPaymentRecord(string actorHeroId, int amount)
        {
            ActorHeroId = actorHeroId;
            Amount = amount;
        }

        public string ActorHeroId { get; }

        public int Amount { get; }
    }

    internal sealed class FakeClock : IPlanClock
    {
        public FakeClock(double initialHours = 100.0)
        {
            CurrentHours = initialHours;
        }

        public double CurrentHours { get; set; }

        public void Advance(double hours)
        {
            CurrentHours += hours;
        }

        public double GetCurrentCampaignHours()
        {
            return CurrentHours;
        }
    }
}
