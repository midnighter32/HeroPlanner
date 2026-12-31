using System;
using System.Collections.Generic;
using HeroPlanner.Core.Calculation;
using HeroPlanner.Core.Models;
using HeroPlanner.Core.Services;
using HeroPlanner.Tests.TestFixtures;
using Xunit;

namespace HeroPlanner.Tests
{
    public sealed class ProgressionPlannerTests
    {
        private readonly GameCatalog _catalog;
        private readonly DefaultLearningRateEvaluator _evaluator;

        public ProgressionPlannerTests()
        {
            _catalog = FakeGameWorld.CreateCatalog();
            _evaluator = new DefaultLearningRateEvaluator(_catalog);
        }

        [Fact]
        public void OrderedFocus_QueueMedicineScoutingMedicine_WithMedicineAtOne_StartsWithScoutingThenMedicine()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator, unspentFocusPoints: 5);
            hero.SetFocus(FakeGameWorld.SkillMedicine, 1);
            hero.SetFocus(FakeGameWorld.SkillScouting, 0);

            var plan = new DevelopmentPlan { FocusMode = SpendMode.Ordered };
            plan.AddFocusStep(FakeGameWorld.SkillMedicine); // local target 1 (already met)
            plan.AddFocusStep(FakeGameWorld.SkillScouting); // local target 1 (unmet -> pick first!)
            plan.AddFocusStep(FakeGameWorld.SkillMedicine); // local target 2 (unmet -> pick second!)

            var first = ProgressionPlanner.NextFocus(hero.GetSnapshot(), plan, _catalog, hero.GetFocusFactor);
            Assert.NotNull(first);
            Assert.Equal(FakeGameWorld.SkillScouting, first.TargetId);
            Assert.Equal(1, first.TargetLevel);
            Assert.Equal(HistoryReasonCode.Ordered, first.ReasonCode);

            Assert.True(hero.AddFocus(first.TargetId));

            var second = ProgressionPlanner.NextFocus(hero.GetSnapshot(), plan, _catalog, hero.GetFocusFactor);
            Assert.NotNull(second);
            Assert.Equal(FakeGameWorld.SkillMedicine, second.TargetId);
            Assert.Equal(2, second.TargetLevel);
            Assert.Equal(HistoryReasonCode.Ordered, second.ReasonCode);

            Assert.True(hero.AddFocus(second.TargetId));

            // All focus targets satisfied -> null
            Assert.Null(ProgressionPlanner.NextFocus(hero.GetSnapshot(), plan, _catalog, hero.GetFocusFactor));
        }

        [Fact]
        public void OrderedMode_ReorderingAndDeletingSteps_UpdatesLocalTargetsAndNextChoiceImmediately()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator, unspentAttrPoints: 5, unspentFocusPoints: 5);
            hero.SetFocus(FakeGameWorld.SkillMedicine, 1);
            hero.SetFocus(FakeGameWorld.SkillScouting, 0);
            hero.SetAttribute(FakeGameWorld.AttrVigor, 2);
            hero.SetAttribute(FakeGameWorld.AttrControl, 1);

            var plan = new DevelopmentPlan
            {
                FocusMode = SpendMode.Ordered,
                AttributeMode = SpendMode.Ordered
            };
            plan.AddFocusStep(FakeGameWorld.SkillMedicine); // idx 0 -> target 1 (met)
            plan.AddFocusStep(FakeGameWorld.SkillScouting); // idx 1 -> target 1 (unmet)
            plan.AddFocusStep(FakeGameWorld.SkillMedicine); // idx 2 -> target 2 (unmet)

            // Move second Medicine before Scouting: [Medicine, Medicine, Scouting]
            Assert.True(plan.MoveFocusStep(2, 1));
            var afterMove = ProgressionPlanner.NextFocus(hero.GetSnapshot(), plan, _catalog, hero.GetFocusFactor);
            Assert.NotNull(afterMove);
            Assert.Equal(FakeGameWorld.SkillMedicine, afterMove.TargetId);
            Assert.Equal(2, afterMove.TargetLevel);

            // Delete one Medicine step -> Medicine target drops from 2 to 1 (already met), Scouting becomes next!
            Assert.True(plan.RemoveFocusStepAt(1));
            Assert.Equal(1, plan.GetFocusTarget(FakeGameWorld.SkillMedicine));
            var afterDelete = ProgressionPlanner.NextFocus(hero.GetSnapshot(), plan, _catalog, hero.GetFocusFactor);
            Assert.NotNull(afterDelete);
            Assert.Equal(FakeGameWorld.SkillScouting, afterDelete.TargetId);

            // Attributes: [Vigor(2), Control(2), Vigor(3)]
            plan.AddAttributeStep(FakeGameWorld.AttrVigor);   // idx 0 -> target 2 (met)
            plan.AddAttributeStep(FakeGameWorld.AttrControl); // idx 1 -> target 2 (unmet)
            plan.AddAttributeStep(FakeGameWorld.AttrVigor);   // idx 2 -> target 3 (unmet)

            var attrBeforeMove = ProgressionPlanner.NextAttribute(hero.GetSnapshot(), plan, _catalog, _evaluator);
            Assert.NotNull(attrBeforeMove);
            Assert.Equal(FakeGameWorld.AttrControl, attrBeforeMove.TargetId);

            // Move second Vigor ahead of Control
            Assert.True(plan.MoveAttributeStep(2, 1));
            var attrAfterMove = ProgressionPlanner.NextAttribute(hero.GetSnapshot(), plan, _catalog, _evaluator);
            Assert.NotNull(attrAfterMove);
            Assert.Equal(FakeGameWorld.AttrVigor, attrAfterMove.TargetId);
            Assert.Equal(3, attrAfterMove.TargetLevel);

            // Remove last Vigor step -> Vigor target returns to 2 (met), Control is chosen
            Assert.True(plan.RemoveLastAttributeStep(FakeGameWorld.AttrVigor));
            Assert.Equal(2, plan.GetAttributeTarget(FakeGameWorld.AttrVigor));
            var attrAfterDelete = ProgressionPlanner.NextAttribute(hero.GetSnapshot(), plan, _catalog, _evaluator);
            Assert.NotNull(attrAfterDelete);
            Assert.Equal(FakeGameWorld.AttrControl, attrAfterDelete.TargetId);
        }

        [Fact]
        public void OrderedMode_SurplusAndAlreadyInvestedStats_AreSkippedWithoutSpending()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator, unspentAttrPoints: 3, unspentFocusPoints: 3);
            // Surplus: hero already exceeds target on Vigor (actual=5 > target=2) and OneHanded (actual=4 > target=2)
            hero.SetAttribute(FakeGameWorld.AttrVigor, 5);
            hero.SetAttribute(FakeGameWorld.AttrEndurance, 2); // exact match to target 2
            hero.SetFocus(FakeGameWorld.SkillOneHanded, 4);
            hero.SetFocus(FakeGameWorld.SkillBow, 2); // exact match to target 2

            var plan = new DevelopmentPlan
            {
                AttributeMode = SpendMode.Ordered,
                FocusMode = SpendMode.Ordered
            };
            plan.AddAttributeStep(FakeGameWorld.AttrVigor);
            plan.AddAttributeStep(FakeGameWorld.AttrEndurance);
            plan.AddFocusStep(FakeGameWorld.SkillOneHanded);
            plan.AddFocusStep(FakeGameWorld.SkillOneHanded);
            plan.AddFocusStep(FakeGameWorld.SkillBow);
            plan.AddFocusStep(FakeGameWorld.SkillBow);

            var state = new HeroPlanState { Plan = plan };
            var result = AuthoritativePlanEngine.ExecutePlan(hero, state, _catalog, _evaluator, new FakeClock());

            Assert.False(result.AnyChange);
            Assert.Equal(0, result.ActionsApplied);
            Assert.Equal(3, hero.UnspentAttributePoints);
            Assert.Equal(3, hero.UnspentFocusPoints);
            Assert.Empty(state.History);
        }

        [Fact]
        public void OrderedFocus_StrictOrder_DoesNotBypassFirstUnmetStepWhenFocusPointsInsufficient()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator, unspentFocusPoints: 1);
            hero.RequiredFocusPointsForSkill = skillId =>
                skillId == FakeGameWorld.SkillMedicine ? 2 : 1;

            var plan = new DevelopmentPlan { FocusMode = SpendMode.Ordered };
            plan.AddFocusStep(FakeGameWorld.SkillMedicine); // costs 2, hero only has 1
            plan.AddFocusStep(FakeGameWorld.SkillScouting); // costs 1, must NOT bypass Medicine!

            var decision = ProgressionPlanner.NextFocus(hero.GetSnapshot(), plan, _catalog, hero.GetFocusFactor);
            Assert.Null(decision);

            // Once hero has 2 points, Medicine IS chosen first
            hero.UnspentFocusPoints = 2;
            var affordable = ProgressionPlanner.NextFocus(hero.GetSnapshot(), plan, _catalog, hero.GetFocusFactor);
            Assert.NotNull(affordable);
            Assert.Equal(FakeGameWorld.SkillMedicine, affordable.TargetId);
        }

        [Fact]
        public void SmartFocus_PicksLowestLearningFactor_AndBreaksTiesByEarliestUnmetStep()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator, unspentFocusPoints: 3);
            hero.SetFocus(FakeGameWorld.SkillOneHanded, 1); // first OneHanded step already met
            hero.SetFocus(FakeGameWorld.SkillBow, 0);
            hero.SetFocus(FakeGameWorld.SkillMedicine, 0);

            var factors = new Dictionary<string, float>
            {
                [FakeGameWorld.SkillOneHanded] = 2.0f,
                [FakeGameWorld.SkillBow] = 0.75f,
                [FakeGameWorld.SkillMedicine] = 1.5f
            };
            hero.FocusFactorOverride = id => factors[id];

            var plan = new DevelopmentPlan { FocusMode = SpendMode.Smart };
            plan.AddFocusStep(FakeGameWorld.SkillOneHanded); // idx 0 (met)
            plan.AddFocusStep(FakeGameWorld.SkillMedicine);  // idx 1 (first unmet for Medicine)
            plan.AddFocusStep(FakeGameWorld.SkillBow);       // idx 2 (first unmet for Bow)
            plan.AddFocusStep(FakeGameWorld.SkillOneHanded); // idx 3 (first unmet for OneHanded)

            // Lowest factor is Bow (0.75)
            var pickLowest = ProgressionPlanner.NextFocus(hero.GetSnapshot(), plan, _catalog, hero.GetFocusFactor);
            Assert.NotNull(pickLowest);
            Assert.Equal(FakeGameWorld.SkillBow, pickLowest.TargetId);
            Assert.Equal(HistoryReasonCode.SmartLowestFactor, pickLowest.ReasonCode);
            Assert.Equal(0.75, pickLowest.Metric, precision: 5);

            // Tie between Medicine (idx 1) and OneHanded (first unmet idx 3, even though idx 0 was met):
            // Medicine has the earliest first UNMET step -> Medicine wins!
            factors[FakeGameWorld.SkillBow] = 3.0f;
            factors[FakeGameWorld.SkillMedicine] = 1.25f;
            factors[FakeGameWorld.SkillOneHanded] = 1.25f;

            var pickTie = ProgressionPlanner.NextFocus(hero.GetSnapshot(), plan, _catalog, hero.GetFocusFactor);
            Assert.NotNull(pickTie);
            Assert.Equal(FakeGameWorld.SkillMedicine, pickTie.TargetId);
            Assert.Equal(HistoryReasonCode.SmartLowestFactor, pickTie.ReasonCode);
            Assert.Equal(1.25, pickTie.Metric, precision: 5);
        }

        [Fact]
        public void SmartAttribute_PicksMaxTotalGainAcrossUniqueRelevantSkills_CountingClosedFocusAndPerkSkillsOnce()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator, unspentAttrPoints: 1);
            // OneHanded focus goal (2) is ALREADY closed; TwoHanded only appears via PerkIds;
            // Riding appears 5 times in FocusSteps; Athletics & Crafting are NOT in plan at all.
            hero.SetFocus(FakeGameWorld.SkillOneHanded, 2);
            hero.SetFocus(FakeGameWorld.SkillScouting, 0);
            hero.SetFocus(FakeGameWorld.SkillRiding, 0);

            var plan = new DevelopmentPlan { AttributeMode = SpendMode.Smart };
            // Put Cunning & Endurance BEFORE Vigor so Vigor can only win by genuine higher gain
            plan.AddAttributeStep(FakeGameWorld.AttrCunning);
            plan.AddAttributeStep(FakeGameWorld.AttrEndurance);
            plan.AddAttributeStep(FakeGameWorld.AttrVigor);

            // Relevant skills:
            // - Scouting (Cunning, 1 skill -> gain +0.5)
            // - Riding (Endurance, 5 duplicate steps -> still 1 unique skill -> gain +0.5; Athletics/Crafting NOT relevant!)
            // - OneHanded (Vigor, focus closed + multiple perks -> counted ONCE -> gain +0.5)
            // - TwoHanded (Vigor, perk-only, no focus step -> counted ONCE -> gain +0.5)
            // Total Vigor gain = +1.0 > Cunning (+0.5) and Endurance (+0.5)
            plan.AddFocusStep(FakeGameWorld.SkillScouting);
            for (int i = 0; i < 5; i++)
            {
                plan.AddFocusStep(FakeGameWorld.SkillRiding);
            }

            plan.AddFocusStep(FakeGameWorld.SkillOneHanded);
            plan.AddFocusStep(FakeGameWorld.SkillOneHanded);
            plan.PerkIds.Add(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25));
            plan.PerkIds.Add(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 75));
            plan.PerkIds.Add(FakeGameWorld.PerkA(FakeGameWorld.SkillTwoHanded, 25));

            var decision = ProgressionPlanner.NextAttribute(hero.GetSnapshot(), plan, _catalog, _evaluator);
            Assert.NotNull(decision);
            Assert.Equal(FakeGameWorld.AttrVigor, decision.TargetId);
            Assert.Equal(HistoryReasonCode.SmartHighestGain, decision.ReasonCode);
            Assert.Equal(1.0, decision.Metric, precision: 4);
        }

        [Fact]
        public void SmartAttribute_ZeroGainAndEqualGainTies_BreakByEarliestFirstUnmetStep()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator, unspentAttrPoints: 1);
            hero.SetAttribute(FakeGameWorld.AttrSocial, 2); // first Social step is already met!
            // Set Scouting & Medicine skill level to 300 with low stats -> learning rate is 0 both before and after +1 (zero gain)
            hero.SetSkillValue(FakeGameWorld.SkillScouting, 300);
            hero.SetSkillValue(FakeGameWorld.SkillMedicine, 300);

            var plan = new DevelopmentPlan { AttributeMode = SpendMode.Smart };
            plan.AddAttributeStep(FakeGameWorld.AttrSocial);       // idx 0 (already met)
            plan.AddAttributeStep(FakeGameWorld.AttrCunning);      // idx 1 (earliest unmet, gain 0)
            plan.AddAttributeStep(FakeGameWorld.AttrIntelligence); // idx 2 (unmet, gain 0)
            plan.AddAttributeStep(FakeGameWorld.AttrSocial);       // idx 3 (unmet, gain 0)

            plan.AddFocusStep(FakeGameWorld.SkillScouting);
            plan.AddFocusStep(FakeGameWorld.SkillMedicine);

            var zeroGainDecision = ProgressionPlanner.NextAttribute(hero.GetSnapshot(), plan, _catalog, _evaluator);
            Assert.NotNull(zeroGainDecision);
            Assert.Equal(FakeGameWorld.AttrCunning, zeroGainDecision.TargetId);
            Assert.Equal(HistoryReasonCode.SmartHighestGain, zeroGainDecision.ReasonCode);
            Assert.Equal(0.0, zeroGainDecision.Metric, precision: 6);

            // Equal positive gain tie: Scouting (skill 0) and Medicine (skill 0) both give +0.5 -> Cunning still wins by earliest unmet step
            hero.SetSkillValue(FakeGameWorld.SkillScouting, 0);
            hero.SetSkillValue(FakeGameWorld.SkillMedicine, 0);
            var positiveTieDecision = ProgressionPlanner.NextAttribute(hero.GetSnapshot(), plan, _catalog, _evaluator);
            Assert.NotNull(positiveTieDecision);
            Assert.Equal(FakeGameWorld.AttrCunning, positiveTieDecision.TargetId);
            Assert.Equal(0.5, positiveTieDecision.Metric, precision: 4);
        }

        [Fact]
        public void SmartFocus_NeverSpendsAboveTarget_EvenWhenLearningFactorIsZero()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator, unspentFocusPoints: 5);
            hero.SetAttribute(FakeGameWorld.AttrVigor, 1);
            hero.SetFocus(FakeGameWorld.SkillOneHanded, 3);
            hero.SetSkillValue(FakeGameWorld.SkillOneHanded, 200); // far above ceiling -> learning rate == 0

            Assert.Equal(0f, hero.GetFocusFactor(FakeGameWorld.SkillOneHanded));

            var plan = new DevelopmentPlan { FocusMode = SpendMode.Smart };
            plan.AddFocusStep(FakeGameWorld.SkillOneHanded);
            plan.AddFocusStep(FakeGameWorld.SkillOneHanded);
            plan.AddFocusStep(FakeGameWorld.SkillOneHanded); // target == 3 == actual

            var state = new HeroPlanState { Plan = plan };
            var result = AuthoritativePlanEngine.ExecutePlan(hero, state, _catalog, _evaluator, new FakeClock());

            Assert.False(result.AnyChange);
            Assert.Equal(3, hero.GetFocus(FakeGameWorld.SkillOneHanded));
            Assert.Equal(5, hero.UnspentFocusPoints);
            Assert.Null(ProgressionPlanner.NextFocus(hero.GetSnapshot(), plan, _catalog, hero.GetFocusFactor));
        }

        [Fact]
        public void IndependentModes_OrderedAttrsWithSmartFocus_And_SmartAttrsWithOrderedFocus()
        {
            // Case 1: Ordered attributes + Smart focus
            var hero1 = FakeGameWorld.CreateHero(_catalog, _evaluator, unspentAttrPoints: 1, unspentFocusPoints: 1);
            hero1.SetSkillValue(FakeGameWorld.SkillBow, 100); // lower factor than Scouting (skill 0)
            hero1.SetSkillValue(FakeGameWorld.SkillScouting, 0);

            var plan1 = new DevelopmentPlan
            {
                AttributeMode = SpendMode.Ordered,
                FocusMode = SpendMode.Smart
            };
            plan1.AddAttributeStep(FakeGameWorld.AttrSocial);  // ordered picks Social despite 0 relevant skills
            plan1.AddAttributeStep(FakeGameWorld.AttrControl); // Bow is relevant
            plan1.AddFocusStep(FakeGameWorld.SkillScouting);   // higher factor
            plan1.AddFocusStep(FakeGameWorld.SkillBow);        // lower factor (0) -> Smart picks Bow!

            var state1 = new HeroPlanState { Plan = plan1 };
            var res1 = AuthoritativePlanEngine.ExecutePlan(hero1, state1, _catalog, _evaluator, new FakeClock());

            Assert.True(res1.AnyChange);
            Assert.Equal(2, res1.ActionsApplied);
            Assert.Equal(2, hero1.GetAttribute(FakeGameWorld.AttrSocial));
            Assert.Equal(1, hero1.GetAttribute(FakeGameWorld.AttrControl));
            Assert.Equal(1, hero1.GetFocus(FakeGameWorld.SkillBow));
            Assert.Equal(0, hero1.GetFocus(FakeGameWorld.SkillScouting));
            Assert.Equal(HistoryReasonCode.Ordered, state1.History[0].ReasonCode);
            Assert.Equal(HistoryReasonCode.SmartLowestFactor, state1.History[1].ReasonCode);

            // Case 2: Smart attributes + Ordered focus
            var hero2 = FakeGameWorld.CreateHero(_catalog, _evaluator, unspentAttrPoints: 1, unspentFocusPoints: 1);
            hero2.SetSkillValue(FakeGameWorld.SkillBow, 100);
            hero2.SetSkillValue(FakeGameWorld.SkillScouting, 0);

            var plan2 = new DevelopmentPlan
            {
                AttributeMode = SpendMode.Smart,
                FocusMode = SpendMode.Ordered
            };
            plan2.AddAttributeStep(FakeGameWorld.AttrSocial);  // 0 relevant skills
            plan2.AddAttributeStep(FakeGameWorld.AttrCunning); // Scouting (skill 0 -> +0.5 gain) -> Smart picks Cunning!
            plan2.AddFocusStep(FakeGameWorld.SkillScouting);   // Ordered picks Scouting even though Bow has lower factor!
            plan2.AddFocusStep(FakeGameWorld.SkillBow);

            var state2 = new HeroPlanState { Plan = plan2 };
            var res2 = AuthoritativePlanEngine.ExecutePlan(hero2, state2, _catalog, _evaluator, new FakeClock());

            Assert.True(res2.AnyChange);
            Assert.Equal(2, res2.ActionsApplied);
            Assert.Equal(1, hero2.GetAttribute(FakeGameWorld.AttrSocial));
            Assert.Equal(2, hero2.GetAttribute(FakeGameWorld.AttrCunning));
            Assert.Equal(1, hero2.GetFocus(FakeGameWorld.SkillScouting));
            Assert.Equal(0, hero2.GetFocus(FakeGameWorld.SkillBow));
            Assert.Equal(HistoryReasonCode.SmartHighestGain, state2.History[0].ReasonCode);
            Assert.Equal(HistoryReasonCode.Ordered, state2.History[1].ReasonCode);
        }

        [Fact]
        public void PerksOnlyPlan_SpendsZeroAttributeOrFocusPoints()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator, unspentAttrPoints: 10, unspentFocusPoints: 10);
            hero.SetSkillValue(FakeGameWorld.SkillOneHanded, 80);

            var plan = new DevelopmentPlan();
            plan.PerkIds.Add(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25));
            plan.PerkIds.Add(FakeGameWorld.PerkB(FakeGameWorld.SkillOneHanded, 75));

            var state = new HeroPlanState { Plan = plan };
            var result = AuthoritativePlanEngine.ExecutePlan(hero, state, _catalog, _evaluator, new FakeClock());

            Assert.True(result.AnyChange);
            Assert.Equal(2, result.ActionsApplied);
            Assert.True(hero.HasPerk(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25)));
            Assert.True(hero.HasPerk(FakeGameWorld.PerkB(FakeGameWorld.SkillOneHanded, 75)));
            Assert.Equal(10, hero.UnspentAttributePoints);
            Assert.Equal(10, hero.UnspentFocusPoints);
        }

        [Fact]
        public void UnmarkedSingleSlotPerk_IsNeverSelectedAutomatically()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator);
            hero.SetSkillValue(FakeGameWorld.SkillOneHanded, 300);

            var plan = new DevelopmentPlan();
            plan.PerkIds.Add(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25));
            plan.PerkIds.Add(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 75));
            // Deliberately omit both OneHanded_50_Single and OneHanded_275_Capstone!

            var state = new HeroPlanState { Plan = plan };
            var result = AuthoritativePlanEngine.ExecutePlan(hero, state, _catalog, _evaluator, new FakeClock());

            Assert.True(result.AnyChange);
            Assert.Equal(2, result.ActionsApplied);
            Assert.True(hero.HasPerk(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25)));
            Assert.True(hero.HasPerk(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 75)));
            Assert.False(hero.HasPerk(FakeGameWorld.PerkSingle(FakeGameWorld.SkillOneHanded, 50)));
            Assert.False(hero.HasPerk(FakeGameWorld.PerkCapstone(FakeGameWorld.SkillOneHanded)));
        }

        [Fact]
        public void ExecutePlan_AppliesPerksBeforeAttributesBeforeFocus_AndReevaluatesAfterEveryPointAndBonusPerk()
        {
            // Hero has Crafting 175 so VigorousSmith (+1 Vigor) and WeaponMasterSmith (+1 OneHanded & +1 TwoHanded focus)
            // are immediately unlockable!
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator, unspentAttrPoints: 1, unspentFocusPoints: 2);
            hero.SetSkillValue(FakeGameWorld.SkillCrafting, 175);
            hero.SetAttribute(FakeGameWorld.AttrVigor, 1);
            hero.SetAttribute(FakeGameWorld.AttrEndurance, 1);
            hero.SetFocus(FakeGameWorld.SkillOneHanded, 0);
            hero.SetFocus(FakeGameWorld.SkillTwoHanded, 0);
            hero.SetFocus(FakeGameWorld.SkillScouting, 0);
            hero.SetFocus(FakeGameWorld.SkillMedicine, 0);

            // Set Scouting skill=20 (slightly lower rate) and Medicine skill=0 (higher rate)
            // After 1 focus goes to Scouting, Scouting rate jumps above Medicine, so 2nd focus goes to Medicine!
            hero.SetSkillValue(FakeGameWorld.SkillScouting, 10);
            hero.SetSkillValue(FakeGameWorld.SkillMedicine, 0);

            var plan = new DevelopmentPlan
            {
                AttributeMode = SpendMode.Ordered,
                FocusMode = SpendMode.Smart
            };
            plan.PerkIds.Add(FakeGameWorld.PerkVigorousSmith);      // +1 Vigor (1 -> 2)
            plan.PerkIds.Add(FakeGameWorld.PerkWeaponMasterSmith);  // +1 OneHanded & +1 TwoHanded focus (0 -> 1)
            plan.AddAttributeStep(FakeGameWorld.AttrVigor);         // target 2 -> ALREADY met by VigorousSmith!
            plan.AddAttributeStep(FakeGameWorld.AttrEndurance);     // target 2 -> receives the 1 unspent attribute point!
            plan.AddFocusStep(FakeGameWorld.SkillOneHanded);        // target 1 -> ALREADY met by WeaponMasterSmith!
            plan.AddFocusStep(FakeGameWorld.SkillScouting);         // target 2
            plan.AddFocusStep(FakeGameWorld.SkillScouting);
            plan.AddFocusStep(FakeGameWorld.SkillMedicine);         // target 2
            plan.AddFocusStep(FakeGameWorld.SkillMedicine);

            var clock = new FakeClock(50.0);
            var state = new HeroPlanState { Plan = plan };

            var result = AuthoritativePlanEngine.ExecutePlan(hero, state, _catalog, _evaluator, clock);

            Assert.True(result.AnyChange);
            Assert.Null(result.ErrorCode);
            // 2 perks + 1 attribute (Endurance) + 2 focuses (Scouting then Medicine) = 5 actions
            Assert.Equal(5, result.ActionsApplied);

            Assert.True(hero.HasPerk(FakeGameWorld.PerkVigorousSmith));
            Assert.True(hero.HasPerk(FakeGameWorld.PerkWeaponMasterSmith));

            // Vigor reached 2 via bonus perk (did NOT waste attribute point on Vigor); Endurance got the attribute point!
            Assert.Equal(2, hero.GetAttribute(FakeGameWorld.AttrVigor));
            Assert.Equal(2, hero.GetAttribute(FakeGameWorld.AttrEndurance));
            Assert.Equal(0, hero.UnspentAttributePoints);

            // OneHanded & TwoHanded reached focus 1 via bonus perk (did NOT spend focus on OneHanded)!
            Assert.Equal(1, hero.GetFocus(FakeGameWorld.SkillOneHanded));
            Assert.Equal(1, hero.GetFocus(FakeGameWorld.SkillTwoHanded));

            // Smart focus re-evaluated after 1st focus spend: Scouting got 1st (rate was lower at skill 10),
            // then Scouting's rate jumped above Medicine (skill 0, focus 0), so Medicine got the 2nd point!
            Assert.Equal(1, hero.GetFocus(FakeGameWorld.SkillScouting));
            Assert.Equal(1, hero.GetFocus(FakeGameWorld.SkillMedicine));
            Assert.Equal(0, hero.UnspentFocusPoints);

            // Verify strict action ordering in history: Perks -> Attributes -> Focus
            Assert.Equal(5, state.History.Count);
            Assert.Equal(HistoryActionKind.Perk, state.History[0].ActionKind);
            Assert.Equal(FakeGameWorld.PerkVigorousSmith, state.History[0].TargetId);
            Assert.Equal(HistoryActionKind.Perk, state.History[1].ActionKind);
            Assert.Equal(FakeGameWorld.PerkWeaponMasterSmith, state.History[1].TargetId);
            Assert.Equal(HistoryActionKind.Attribute, state.History[2].ActionKind);
            Assert.Equal(FakeGameWorld.AttrEndurance, state.History[2].TargetId);
            Assert.Equal(HistoryActionKind.Focus, state.History[3].ActionKind);
            Assert.Equal(FakeGameWorld.SkillScouting, state.History[3].TargetId);
            Assert.Equal(HistoryActionKind.Focus, state.History[4].ActionKind);
            Assert.Equal(FakeGameWorld.SkillMedicine, state.History[4].TargetId);
        }

        [Fact]
        public void RepeatedExecutePlan_WithNoNewPointsOrSkills_MakesZeroMutationsAndAddsZeroHistory()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator, unspentAttrPoints: 1, unspentFocusPoints: 1);
            hero.SetSkillValue(FakeGameWorld.SkillOneHanded, 30);

            var plan = new DevelopmentPlan();
            plan.AddAttributeStep(FakeGameWorld.AttrVigor);
            plan.AddFocusStep(FakeGameWorld.SkillOneHanded);
            plan.PerkIds.Add(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25));

            var state = new HeroPlanState { Plan = plan };
            var clock = new FakeClock(10.0);

            var firstPass = AuthoritativePlanEngine.ExecutePlan(hero, state, _catalog, _evaluator, clock);
            Assert.True(firstPass.AnyChange);
            Assert.Equal(3, firstPass.ActionsApplied);
            Assert.Equal(3, state.History.Count);

            clock.Advance(24.0);
            var secondPass = AuthoritativePlanEngine.ExecutePlan(hero, state, _catalog, _evaluator, clock);

            Assert.False(secondPass.AnyChange);
            Assert.Equal(0, secondPass.ActionsApplied);
            Assert.Null(secondPass.ErrorCode);
            Assert.Equal(3, state.History.Count);
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, true)]
        public void LoopGuard_WhenAddAttributeFailsToIncreaseStat_StopsCleanlyWithDiagnosticError(
            bool returnFalse,
            bool silentNoOp)
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator, unspentAttrPoints: 5);
            hero.FailAddAttribute = returnFalse;
            hero.FailAddAttributeSilently = silentNoOp;

            var plan = new DevelopmentPlan();
            plan.AddAttributeStep(FakeGameWorld.AttrVigor);
            plan.AddAttributeStep(FakeGameWorld.AttrVigor);

            var state = new HeroPlanState { Plan = plan };
            var result = AuthoritativePlanEngine.ExecutePlan(hero, state, _catalog, _evaluator, new FakeClock());

            Assert.False(result.AnyChange);
            Assert.Equal(0, result.ActionsApplied);
            Assert.Equal(PlanMessageCodes.ErrExecutionAttributeFailed, result.ErrorCode);
            Assert.Equal(1, hero.AddAttributeCalls);
            Assert.Empty(state.History);
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, true)]
        public void LoopGuard_WhenAddFocusFailsToIncreaseStat_StopsCleanlyWithDiagnosticError(
            bool returnFalse,
            bool silentNoOp)
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator, unspentFocusPoints: 5);
            hero.FailAddFocus = returnFalse;
            hero.FailAddFocusSilently = silentNoOp;

            var plan = new DevelopmentPlan();
            plan.AddFocusStep(FakeGameWorld.SkillOneHanded);
            plan.AddFocusStep(FakeGameWorld.SkillOneHanded);

            var state = new HeroPlanState { Plan = plan };
            var result = AuthoritativePlanEngine.ExecutePlan(hero, state, _catalog, _evaluator, new FakeClock());

            Assert.False(result.AnyChange);
            Assert.Equal(0, result.ActionsApplied);
            Assert.Equal(PlanMessageCodes.ErrExecutionFocusFailed, result.ErrorCode);
            Assert.Equal(1, hero.AddFocusCalls);
            Assert.Empty(state.History);
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, true)]
        public void LoopGuard_WhenAddPerkFailsToGrantPerk_StopsCleanlyWithDiagnosticError(
            bool returnFalse,
            bool silentNoOp)
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator);
            hero.SetSkillValue(FakeGameWorld.SkillOneHanded, 50);
            hero.FailAddPerk = returnFalse;
            hero.FailAddPerkSilently = silentNoOp;

            var plan = new DevelopmentPlan();
            plan.PerkIds.Add(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25));

            var state = new HeroPlanState { Plan = plan };
            var result = AuthoritativePlanEngine.ExecutePlan(hero, state, _catalog, _evaluator, new FakeClock());

            Assert.False(result.AnyChange);
            Assert.Equal(0, result.ActionsApplied);
            Assert.Equal(PlanMessageCodes.ErrExecutionPerkFailed, result.ErrorCode);
            Assert.Equal(1, hero.AddPerkCalls);
            Assert.Empty(state.History);
        }

        [Fact]
        public void HistoryRingBuffer_CapsAtThirtyEntries_TrimsOldest_AndReturnsNewestFirst()
        {
            var state = new HeroPlanState();

            for (int i = 1; i <= 35; i++)
            {
                state.AddHistoryEntry(new PlanHistoryEntry
                {
                    TimestampHours = i * 10.0,
                    ActionKind = HistoryActionKind.Focus,
                    TargetId = "Skill_" + i,
                    BeforeValue = i - 1,
                    AfterValue = i,
                    ReasonCode = HistoryReasonCode.Ordered,
                    MetricOrPrice = 0.0
                });
            }

            Assert.Equal(HeroPlanState.MaxHistoryEntries, state.History.Count);
            Assert.Equal("Skill_6", state.History[0].TargetId);
            Assert.Equal("Skill_35", state.History[29].TargetId);

            var newestFirst = state.GetHistoryNewestFirst();
            Assert.Equal(30, newestFirst.Count);
            Assert.Equal("Skill_35", newestFirst[0].TargetId);
            Assert.Equal("Skill_6", newestFirst[29].TargetId);
        }
    }
}
