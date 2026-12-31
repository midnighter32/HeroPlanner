using System;
using System.Collections.Generic;
using HeroPlanner.Core.Calculation;
using HeroPlanner.Core.Models;
using HeroPlanner.Tests.TestFixtures;
using Xunit;

namespace HeroPlanner.Tests
{
    public sealed class PlanCalculatorAndReachabilityTests
    {
        private readonly GameCatalog _catalog;
        private readonly DefaultLearningRateEvaluator _evaluator;

        public PlanCalculatorAndReachabilityTests()
        {
            _catalog = FakeGameWorld.CreateCatalog();
            _evaluator = new DefaultLearningRateEvaluator(_catalog);
        }

        [Fact]
        public void EmptyTemplate_HasZeroStepsAndRequiredLevelOne()
        {
            var plan = new DevelopmentPlan();

            var summary = PlanCalculator.GetBudgetSummary(plan, _catalog.Rules);

            Assert.Equal(0, summary.AttributeStepCount);
            Assert.Equal(0, summary.FocusStepCount);
            Assert.Equal(1, summary.RequiredLevel);
            Assert.Equal(1, PlanCalculator.GetRequiredLevel(plan, _catalog.Rules));
        }

        [Fact]
        public void DefaultRules_TenAttributeStepsAndEightFocusSteps_BothAlignAtLevelFour()
        {
            var plan = new DevelopmentPlan();
            for (int i = 0; i < 10; i++)
            {
                plan.AddAttributeStep(i < 5 ? FakeGameWorld.AttrVigor : FakeGameWorld.AttrEndurance);
            }

            for (int i = 0; i < 8; i++)
            {
                plan.AddFocusStep(i < 4 ? FakeGameWorld.SkillOneHanded : FakeGameWorld.SkillAthletics);
            }

            var summary = PlanCalculator.GetBudgetSummary(plan, _catalog.Rules);

            Assert.Equal(10, summary.AttributeStepCount);
            Assert.Equal(8, summary.FocusStepCount);
            Assert.Equal(4, summary.RequiredLevel);
        }

        [Fact]
        public void DefaultRules_TenAttributeStepsAndNineFocusSteps_RequiresLevelFive()
        {
            var plan = new DevelopmentPlan();
            for (int i = 0; i < 10; i++)
            {
                plan.AddAttributeStep(i < 5 ? FakeGameWorld.AttrVigor : FakeGameWorld.AttrEndurance);
            }

            for (int i = 0; i < 9; i++)
            {
                plan.AddFocusStep(i < 5 ? FakeGameWorld.SkillOneHanded : FakeGameWorld.SkillAthletics);
            }

            Assert.Equal(5, PlanCalculator.GetRequiredLevel(plan, _catalog.Rules));
        }

        [Fact]
        public void DefaultRules_ElevenAttributeStepsAndEightFocusSteps_AttributeRateDrivesLevelEight()
        {
            var plan = new DevelopmentPlan();
            for (int i = 0; i < 11; i++)
            {
                plan.AddAttributeStep(i < 6 ? FakeGameWorld.AttrVigor : FakeGameWorld.AttrEndurance);
            }

            for (int i = 0; i < 8; i++)
            {
                plan.AddFocusStep(i < 4 ? FakeGameWorld.SkillOneHanded : FakeGameWorld.SkillAthletics);
            }

            Assert.Equal(8, PlanCalculator.GetRequiredLevel(plan, _catalog.Rules));
        }

        [Fact]
        public void CustomDevelopmentRules_AreRespectedWithoutHardcoding()
        {
            var customRules = new DevelopmentRules
            {
                AttributeCount = 7,
                AttributePointsAtStart = 10,
                LevelsPerAttributePoint = 3,
                FocusPointsAtStart = 2,
                FocusPointsPerLevel = 2,
                MaxAttribute = 12,
                MaxFocusPerSkill = 6
            };

            // 7 + 5 = 12 total attrs -> needs 2 from levels -> 2 * 3 = level 6
            // 9 focus -> extra 7 -> ceil(7 / 2) = 4 levels -> 1 + 4 = level 5
            var plan = new DevelopmentPlan();
            for (int i = 0; i < 5; i++)
            {
                plan.AddAttributeStep(FakeGameWorld.AttrVigor);
            }

            for (int i = 0; i < 9; i++)
            {
                plan.AddFocusStep(i < 5 ? FakeGameWorld.SkillOneHanded : FakeGameWorld.SkillBow);
            }

            Assert.Equal(6, PlanCalculator.GetRequiredLevel(plan, customRules));

            // Raise focus steps to 13 -> extra 11 -> ceil(11 / 2) = 6 -> 1 + 6 = level 7
            for (int i = 0; i < 4; i++)
            {
                plan.AddFocusStep(FakeGameWorld.SkillMedicine);
            }

            Assert.Equal(7, PlanCalculator.GetRequiredLevel(plan, customRules));
        }

        [Fact]
        public void Reachability_AttrOneFocusZero_ForbidsPerkTwentyFive()
        {
            var projection = new LearningProjection();
            var emptyPlan = new DevelopmentPlan();
            var projected = projection.GetProjectedStats(emptyPlan, _catalog, heroOrNull: null);

            int ceiling = projection.GetSkillCeiling(
                FakeGameWorld.SkillOneHanded,
                projected.Attributes,
                projected.GetFocus(FakeGameWorld.SkillOneHanded),
                projected.GetStartingSkillLevel(FakeGameWorld.SkillOneHanded),
                _catalog,
                _evaluator);

            Assert.True(ceiling < 25, "Expected ceiling < 25 at attr=1/focus=0, got " + ceiling);
            Assert.False(projection.IsPerkReachable(
                FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25),
                emptyPlan,
                _catalog,
                _evaluator,
                heroOrNull: null));
        }

        [Fact]
        public void Reachability_AttrThreeFocusTwo_AllowsPerk100AndForbidsPerk125()
        {
            var projection = new LearningProjection();
            var plan = new DevelopmentPlan();
            // Base attr is 1, so 2 steps -> attr target 3
            plan.AddAttributeStep(FakeGameWorld.AttrVigor);
            plan.AddAttributeStep(FakeGameWorld.AttrVigor);
            // 2 focus steps -> focus target 2
            plan.AddFocusStep(FakeGameWorld.SkillOneHanded);
            plan.AddFocusStep(FakeGameWorld.SkillOneHanded);

            var projected = projection.GetProjectedStats(plan, _catalog, heroOrNull: null);
            int ceiling = projection.GetSkillCeiling(
                FakeGameWorld.SkillOneHanded,
                projected.Attributes,
                projected.GetFocus(FakeGameWorld.SkillOneHanded),
                projected.GetStartingSkillLevel(FakeGameWorld.SkillOneHanded),
                _catalog,
                _evaluator);

            Assert.InRange(ceiling, 100, 124);
            Assert.True(projection.IsPerkReachable(
                FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 100),
                plan,
                _catalog,
                _evaluator,
                heroOrNull: null));
            Assert.False(projection.IsPerkReachable(
                FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 125),
                plan,
                _catalog,
                _evaluator,
                heroOrNull: null));
        }

        [Fact]
        public void ReducingFocus_PrunesUnreachablePerksOnlyFromDraft_WithoutTouchingHeroState()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator);
            hero.SetAttribute(FakeGameWorld.AttrVigor, 1);
            hero.SetFocus(FakeGameWorld.SkillOneHanded, 0);
            hero.SetSkillValue(FakeGameWorld.SkillOneHanded, 30);
            hero.GrantPerkDirectly(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25));

            var draft = new DevelopmentPlan();
            draft.AddAttributeStep(FakeGameWorld.AttrVigor); // 2
            draft.AddAttributeStep(FakeGameWorld.AttrVigor); // 3
            draft.AddFocusStep(FakeGameWorld.SkillOneHanded); // 1
            draft.AddFocusStep(FakeGameWorld.SkillOneHanded); // 2
            draft.PerkIds.Add(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25));
            draft.PerkIds.Add(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 75));
            draft.PerkIds.Add(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 100));

            var projection = new LearningProjection();
            var snapshotBefore = hero.GetSnapshot();

            // At Vigor=3, Focus=2 (ceiling 112), all three perks are reachable
            Assert.Empty(projection.PruneUnreachablePerks(draft, _catalog, _evaluator, snapshotBefore));
            Assert.Equal(3, draft.PerkIds.Count);

            // Reduce focus from 2 -> 1 (at Vigor=3, Focus=1 -> limit=50, ceiling=72: 75 and 100 become unreachable)
            Assert.True(draft.RemoveLastFocusStep(FakeGameWorld.SkillOneHanded));
            var removed = projection.PruneUnreachablePerks(draft, _catalog, _evaluator, snapshotBefore);

            Assert.Equal(
                new[]
                {
                    FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 75),
                    FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 100)
                },
                removed);
            Assert.Single(draft.PerkIds);
            Assert.Contains(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25), draft.PerkIds);

            // Hero state is completely untouched
            Assert.Equal(1, hero.GetAttribute(FakeGameWorld.AttrVigor));
            Assert.Equal(0, hero.GetFocus(FakeGameWorld.SkillOneHanded));
            Assert.Equal(30, hero.GetSkillValue(FakeGameWorld.SkillOneHanded));
            Assert.True(hero.HasPerk(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25)));
        }

        [Fact]
        public void HeroWithActualSkill125_AllowsPerk125WithoutNewGoals_StandaloneDoesNot_AndPortableCopyCapturesHeroBase()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator);
            hero.SetAttribute(FakeGameWorld.AttrVigor, 4);
            hero.SetFocus(FakeGameWorld.SkillOneHanded, 3);
            hero.SetSkillValue(FakeGameWorld.SkillOneHanded, 125);
            var heroSnap = hero.GetSnapshot();

            // Plan has NO attribute or focus steps at all, only perk 125
            var heroPlan = new DevelopmentPlan();
            string perk125 = FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 125);
            heroPlan.PerkIds.Add(perk125);

            var projection = new LearningProjection();

            // Allowed for this hero because actual skill is already 125 (even with no new attr/focus goals)
            Assert.True(projection.IsPerkReachable(perk125, heroPlan, _catalog, _evaluator, heroSnap));

            // Even if the hero's actual attr/focus were 1/0 (e.g. after external stat change), skill 125 still allows perk 125
            var lowStatHero = heroSnap.WithOverrides(
                attributes: new Dictionary<string, int> { [FakeGameWorld.AttrVigor] = 1 },
                focuses: new Dictionary<string, int> { [FakeGameWorld.SkillOneHanded] = 0 });
            Assert.True(projection.IsPerkReachable(perk125, heroPlan, _catalog, _evaluator, lowStatHero));

            // Standalone portable build (heroOrNull: null) forbids perk 125
            Assert.False(projection.IsPerkReachable(perk125, heroPlan, _catalog, _evaluator, heroOrNull: null));

            var dependentPerks = projection.FindHeroDependentPerks(heroPlan, _catalog, _evaluator);
            Assert.Single(dependentPerks);
            Assert.Equal(perk125, dependentPerks[0]);

            // BuildPortableCopyWithHeroBase copies hero's actual stats (Vigor=4 -> 3 steps, OneHanded focus=3 -> 3 steps)
            // without mutating the original heroPlan
            var portableCopy = projection.BuildPortableCopyWithHeroBase(heroPlan, heroSnap, _catalog, _evaluator);

            Assert.Empty(heroPlan.AttributeSteps);
            Assert.Empty(heroPlan.FocusSteps);

            Assert.Equal(4, portableCopy.GetAttributeTarget(FakeGameWorld.AttrVigor));
            Assert.Equal(3, portableCopy.GetFocusTarget(FakeGameWorld.SkillOneHanded));
            Assert.Contains(perk125, portableCopy.PerkIds);
            Assert.True(projection.IsPerkReachable(perk125, portableCopy, _catalog, _evaluator, heroOrNull: null));
            Assert.Empty(projection.FindHeroDependentPerks(portableCopy, _catalog, _evaluator));
        }

        [Fact]
        public void BuildPlanFromHero_SnapshotsActualStatsAndOwnedPerksInCatalogOrder()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator);
            hero.SetAttribute(FakeGameWorld.AttrVigor, 4);
            hero.SetAttribute(FakeGameWorld.AttrIntelligence, 3);
            hero.SetFocus(FakeGameWorld.SkillOneHanded, 2);
            hero.SetFocus(FakeGameWorld.SkillMedicine, 1);
            hero.GrantPerkDirectly(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25));
            hero.GrantPerkDirectly(FakeGameWorld.PerkB(FakeGameWorld.SkillMedicine, 25));

            var built = PlanCalculator.BuildPlanFromHero(hero.GetSnapshot(), _catalog);

            Assert.Equal(SpendMode.Ordered, built.FocusMode);
            Assert.Equal(SpendMode.Ordered, built.AttributeMode);
            Assert.Equal(4, built.GetAttributeTarget(FakeGameWorld.AttrVigor));
            Assert.Equal(3, built.GetAttributeTarget(FakeGameWorld.AttrIntelligence));
            Assert.Equal(1, built.GetAttributeTarget(FakeGameWorld.AttrEndurance));
            Assert.Equal(2, built.GetFocusTarget(FakeGameWorld.SkillOneHanded));
            Assert.Equal(1, built.GetFocusTarget(FakeGameWorld.SkillMedicine));
            Assert.Equal(
                new[]
                {
                    FakeGameWorld.AttrVigor,
                    FakeGameWorld.AttrVigor,
                    FakeGameWorld.AttrVigor,
                    FakeGameWorld.AttrIntelligence,
                    FakeGameWorld.AttrIntelligence
                },
                built.AttributeSteps);
            Assert.Equal(
                new[]
                {
                    FakeGameWorld.SkillOneHanded,
                    FakeGameWorld.SkillOneHanded,
                    FakeGameWorld.SkillMedicine
                },
                built.FocusSteps);
            Assert.Contains(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25), built.PerkIds);
            Assert.Contains(FakeGameWorld.PerkB(FakeGameWorld.SkillMedicine, 25), built.PerkIds);
        }

        [Fact]
        public void MultiAttributeSkill_AveragesAllGoverningAttributes()
        {
            // CombinedArms is governed by Vigor and Intelligence
            var attrsEqual = new Dictionary<string, int>
            {
                [FakeGameWorld.AttrVigor] = 3,
                [FakeGameWorld.AttrIntelligence] = 3
            };
            var attrsAsymmetricA = new Dictionary<string, int>
            {
                [FakeGameWorld.AttrVigor] = 5,
                [FakeGameWorld.AttrIntelligence] = 1
            };
            var attrsAsymmetricB = new Dictionary<string, int>
            {
                [FakeGameWorld.AttrVigor] = 1,
                [FakeGameWorld.AttrIntelligence] = 5
            };
            var attrsFractional = new Dictionary<string, int>
            {
                [FakeGameWorld.AttrVigor] = 4,
                [FakeGameWorld.AttrIntelligence] = 3
            };

            // Average of (5, 1) and (1, 5) both equal (3, 3) => 3.0
            float limitEqual = _evaluator.CalculateLearningLimit(attrsEqual, 2, FakeGameWorld.SkillCombinedArms);
            float limitAsymA = _evaluator.CalculateLearningLimit(attrsAsymmetricA, 2, FakeGameWorld.SkillCombinedArms);
            float limitAsymB = _evaluator.CalculateLearningLimit(attrsAsymmetricB, 2, FakeGameWorld.SkillCombinedArms);
            float limitFrac = _evaluator.CalculateLearningLimit(attrsFractional, 2, FakeGameWorld.SkillCombinedArms);

            Assert.Equal(80f, limitEqual, precision: 4);
            Assert.Equal(limitEqual, limitAsymA, precision: 4);
            Assert.Equal(limitEqual, limitAsymB, precision: 4);
            // Average of (4, 3) = 3.5 -> (3.5 - 1) * 10 + 2 * 30 = 85
            Assert.Equal(85f, limitFrac, precision: 4);

            float rateEqual = _evaluator.CalculateLearningRate(attrsEqual, 2, 50, FakeGameWorld.SkillCombinedArms);
            float rateAsymA = _evaluator.CalculateLearningRate(attrsAsymmetricA, 2, 50, FakeGameWorld.SkillCombinedArms);
            float rateAsymB = _evaluator.CalculateLearningRate(attrsAsymmetricB, 2, 50, FakeGameWorld.SkillCombinedArms);
            float rateFrac = _evaluator.CalculateLearningRate(attrsFractional, 2, 50, FakeGameWorld.SkillCombinedArms);

            Assert.Equal(rateEqual, rateAsymA, precision: 4);
            Assert.Equal(rateEqual, rateAsymB, precision: 4);
            Assert.True(rateFrac > rateEqual);

            var projection = new LearningProjection();
            int ceilingEqual = projection.GetSkillCeiling(FakeGameWorld.SkillCombinedArms, attrsEqual, 2, 0, _catalog, _evaluator);
            int ceilingAsymB = projection.GetSkillCeiling(FakeGameWorld.SkillCombinedArms, attrsAsymmetricB, 2, 0, _catalog, _evaluator);
            int ceilingFrac = projection.GetSkillCeiling(FakeGameWorld.SkillCombinedArms, attrsFractional, 2, 0, _catalog, _evaluator);

            Assert.Equal(ceilingEqual, ceilingAsymB);
            Assert.True(ceilingFrac > ceilingEqual);
        }

        [Fact]
        public void LearningProjection_CachesRepeatedQueriesAndRecomputesWhenRelevantInputsChange()
        {
            var countingEvaluator = new CountingLearningRateEvaluator(_evaluator);
            var projection = new LearningProjection();

            var attrs = new Dictionary<string, int>
            {
                [FakeGameWorld.AttrVigor] = 3,
                [FakeGameWorld.AttrControl] = 1
            };

            int first = projection.GetSkillCeiling(FakeGameWorld.SkillOneHanded, attrs, 2, 0, _catalog, countingEvaluator);
            int callsAfterFirst = countingEvaluator.RateCalls;
            Assert.True(callsAfterFirst > 0);
            Assert.Equal(1, projection.CacheCount);

            // Exact repeat -> cache hit (0 new evaluator calls)
            int second = projection.GetSkillCeiling(FakeGameWorld.SkillOneHanded, attrs, 2, 0, _catalog, countingEvaluator);
            Assert.Equal(first, second);
            Assert.Equal(callsAfterFirst, countingEvaluator.RateCalls);
            Assert.Equal(1, projection.CacheCount);

            // Changing an UNRELATED attribute (Control does not govern OneHanded) -> still cache hit!
            attrs[FakeGameWorld.AttrControl] = 5;
            int third = projection.GetSkillCeiling(FakeGameWorld.SkillOneHanded, attrs, 2, 0, _catalog, countingEvaluator);
            Assert.Equal(first, third);
            Assert.Equal(callsAfterFirst, countingEvaluator.RateCalls);
            Assert.Equal(1, projection.CacheCount);

            // Changing focus -> recomputes and caches new entry
            int raisedFocus = projection.GetSkillCeiling(FakeGameWorld.SkillOneHanded, attrs, 3, 0, _catalog, countingEvaluator);
            Assert.True(raisedFocus > first);
            Assert.True(countingEvaluator.RateCalls > callsAfterFirst);
            Assert.Equal(2, projection.CacheCount);

            int callsAfterFocusChange = countingEvaluator.RateCalls;

            // Changing governing attribute (Vigor) -> recomputes
            attrs[FakeGameWorld.AttrVigor] = 4;
            int raisedAttr = projection.GetSkillCeiling(FakeGameWorld.SkillOneHanded, attrs, 3, 0, _catalog, countingEvaluator);
            Assert.True(raisedAttr > raisedFocus);
            Assert.True(countingEvaluator.RateCalls > callsAfterFocusChange);
            Assert.Equal(3, projection.CacheCount);

            // ClearCache forces recomputation
            int callsBeforeClear = countingEvaluator.RateCalls;
            projection.ClearCache();
            Assert.Equal(0, projection.CacheCount);
            int afterClear = projection.GetSkillCeiling(FakeGameWorld.SkillOneHanded, attrs, 3, 0, _catalog, countingEvaluator);
            Assert.Equal(raisedAttr, afterClear);
            Assert.True(countingEvaluator.RateCalls > callsBeforeClear);
            Assert.Equal(1, projection.CacheCount);
        }

        [Fact]
        public void HeroRequiredLevel_AccountsForCurrentLevelUnspentPointsAndMultipleOfFourAttributeGrants()
        {
            // Level 1 hero with 0 unspent points needing 5 new attr points -> levels 4, 8, 12, 16, 20
            var level1 = FakeGameWorld.CreateHero(_catalog, _evaluator, level: 1, unspentAttrPoints: 0, unspentFocusPoints: 0);
            level1.SetAttribute(FakeGameWorld.AttrVigor, 3);
            var plan1 = new DevelopmentPlan();
            for (int i = 0; i < 7; i++)
            {
                plan1.AddAttributeStep(FakeGameWorld.AttrVigor); // target = 8 -> +5 over actual 3
            }

            var summary1 = PlanCalculator.GetHeroBudgetSummary(plan1, level1.GetSnapshot(), _catalog.Rules);
            Assert.Equal(5, summary1.RemainingAttributePoints);
            Assert.Equal(0, summary1.RemainingFocusPoints);
            Assert.Equal(20, summary1.RequiredLevel);

            // Level 18 hero with 0 unspent points needing 3 more attr points -> levels 20, 24, 28
            var level18 = FakeGameWorld.CreateHero(_catalog, _evaluator, level: 18, unspentAttrPoints: 0, unspentFocusPoints: 0);
            level18.SetAttribute(FakeGameWorld.AttrVigor, 3);
            var plan18 = new DevelopmentPlan();
            for (int i = 0; i < 5; i++)
            {
                plan18.AddAttributeStep(FakeGameWorld.AttrVigor); // target = 6 -> +3 over actual 3
            }

            var summary18 = PlanCalculator.GetHeroBudgetSummary(plan18, level18.GetSnapshot(), _catalog.Rules);
            Assert.Equal(3, summary18.RemainingAttributePoints);
            Assert.Equal(28, summary18.RequiredLevel);

            // Level 20 hero with 1 unspent attr point needing 3 more attr points -> 1 now + levels 24, 28
            var level20 = FakeGameWorld.CreateHero(_catalog, _evaluator, level: 20, unspentAttrPoints: 1, unspentFocusPoints: 2);
            level20.SetAttribute(FakeGameWorld.AttrVigor, 3);
            level20.SetFocus(FakeGameWorld.SkillOneHanded, 4);
            var plan20 = plan18.Clone();
            for (int i = 0; i < 5; i++)
            {
                plan20.AddFocusStep(FakeGameWorld.SkillOneHanded); // target 5 -> +1 focus (covered by 2 unspent)
            }

            var summary20 = PlanCalculator.GetHeroBudgetSummary(plan20, level20.GetSnapshot(), _catalog.Rules);
            Assert.Equal(3, summary20.RemainingAttributePoints);
            Assert.Equal(1, summary20.RemainingFocusPoints);
            Assert.Equal(28, summary20.RequiredLevel);

            // Level 41 hero with 0 remaining steps stays at level 41 (not inflated or dropped to 1)
            var level41 = FakeGameWorld.CreateHero(_catalog, _evaluator, level: 41, unspentAttrPoints: 0, unspentFocusPoints: 0);
            level41.SetAttribute(FakeGameWorld.AttrVigor, 10);
            var baseline41 = PlanCalculator.BuildPlanFromHero(level41.GetSnapshot(), _catalog);
            var summary41 = PlanCalculator.GetHeroBudgetSummary(baseline41, level41.GetSnapshot(), _catalog.Rules);
            Assert.Equal(0, summary41.RemainingAttributePoints);
            Assert.Equal(0, summary41.RemainingFocusPoints);
            Assert.Equal(41, summary41.RequiredLevel);
        }

        [Fact]
        public void EnsureHeroFloorAndPartition_SeedsCurrentStatsAndPreservesPendingExecutionOrder()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator, level: 18, unspentAttrPoints: 2, unspentFocusPoints: 2);
            hero.SetAttribute(FakeGameWorld.AttrVigor, 3);
            hero.SetAttribute(FakeGameWorld.AttrEndurance, 2);
            hero.SetFocus(FakeGameWorld.SkillOneHanded, 4);
            hero.SetFocus(FakeGameWorld.SkillAthletics, 1);
            var snap = hero.GetSnapshot();

            // Mixed template order: Endurance->3 (pending) comes BEFORE Vigor->4 (pending), with satisfied steps interspersed
            var plan = new DevelopmentPlan();
            plan.AddAttributeStep(FakeGameWorld.AttrVigor);     // -> 2 (satisfied)
            plan.AddAttributeStep(FakeGameWorld.AttrEndurance); // -> 2 (satisfied)
            plan.AddAttributeStep(FakeGameWorld.AttrEndurance); // -> 3 (pending #1)
            plan.AddAttributeStep(FakeGameWorld.AttrVigor);     // -> 3 (satisfied)
            plan.AddAttributeStep(FakeGameWorld.AttrVigor);     // -> 4 (pending #2)

            plan.AddFocusStep(FakeGameWorld.SkillAthletics); // -> 1 (satisfied)
            plan.AddFocusStep(FakeGameWorld.SkillAthletics); // -> 2 (pending #1)
            plan.AddFocusStep(FakeGameWorld.SkillOneHanded); // -> 1 (satisfied, below hero's 4!)

            var decisionBeforeAttr = ProgressionPlanner.NextAttribute(snap, plan, _catalog, _evaluator);
            var decisionBeforeFocus = ProgressionPlanner.NextFocus(snap, plan, _catalog, s => 1f);

            var part = PlanCalculator.EnsureHeroFloorAndPartition(plan, snap, _catalog);

            // Baseline padded for Vigor(2 steps) + Endurance(1 step) = 3 baseline; pending = [Endurance, Vigor] (2)
            Assert.Equal(3, part.BaselineAttributeCount);
            Assert.Equal(2, part.PendingAttributeCount);
            Assert.Equal(FakeGameWorld.AttrEndurance, plan.AttributeSteps[3]);
            Assert.Equal(FakeGameWorld.AttrVigor, plan.AttributeSteps[4]);

            // Focus baseline padded for OneHanded(4) + Athletics(1) = 5 baseline; pending = [Athletics] (1)
            Assert.Equal(5, part.BaselineFocusCount);
            Assert.Equal(1, part.PendingFocusCount);
            Assert.Equal(4, plan.GetFocusTarget(FakeGameWorld.SkillOneHanded));
            Assert.Equal(2, plan.GetFocusTarget(FakeGameWorld.SkillAthletics));
            Assert.Equal(FakeGameWorld.SkillAthletics, plan.FocusSteps[5]);

            // Adding +1 to OneHanded immediately raises target to 5 on the very first click
            plan.AddFocusStep(FakeGameWorld.SkillOneHanded);
            Assert.Equal(5, plan.GetFocusTarget(FakeGameWorld.SkillOneHanded));

            // Next spend decisions are identical before and after partitioning
            var decisionAfterAttr = ProgressionPlanner.NextAttribute(snap, plan, _catalog, _evaluator);
            var decisionAfterFocus = ProgressionPlanner.NextFocus(snap, plan, _catalog, s => 1f);
            Assert.Equal(decisionBeforeAttr.TargetId, decisionAfterAttr.TargetId);
            Assert.Equal(decisionBeforeFocus.TargetId, decisionAfterFocus.TargetId);

            // Idempotent when called again
            var beforeSecond = plan.Clone();
            var part2 = PlanCalculator.EnsureHeroFloorAndPartition(plan, snap, _catalog);
            Assert.Equal(part.BaselineAttributeCount, part2.BaselineAttributeCount);
            Assert.Equal(part.PendingAttributeCount, part2.PendingAttributeCount);
            Assert.True(plan.ContentEquals(beforeSecond));
        }

        private sealed class CountingLearningRateEvaluator : ILearningRateEvaluator
        {
            private readonly ILearningRateEvaluator _inner;

            public CountingLearningRateEvaluator(ILearningRateEvaluator inner)
            {
                _inner = inner;
            }

            public int RateCalls { get; private set; }

            public float CalculateLearningRate(
                IReadOnlyDictionary<string, int> attributeValues,
                int focusValue,
                int skillLevel,
                string skillId)
            {
                RateCalls++;
                return _inner.CalculateLearningRate(attributeValues, focusValue, skillLevel, skillId);
            }

            public float CalculateLearningLimit(
                IReadOnlyDictionary<string, int> attributeValues,
                int focusValue,
                string skillId)
            {
                return _inner.CalculateLearningLimit(attributeValues, focusValue, skillId);
            }
        }
    }
}
