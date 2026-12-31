using System;
using System.Collections.Generic;
using HeroPlanner.Core.Calculation;
using HeroPlanner.Core.Models;
using HeroPlanner.Core.Serialization;
using HeroPlanner.Core.Services;
using HeroPlanner.Tests.TestFixtures;
using Xunit;

namespace HeroPlanner.Tests
{
    public sealed class AuthoritativeEngineAndPaidResetTests
    {
        private readonly GameCatalog _catalog;
        private readonly DefaultLearningRateEvaluator _evaluator;

        public AuthoritativeEngineAndPaidResetTests()
        {
            _catalog = FakeGameWorld.CreateCatalog();
            _evaluator = new DefaultLearningRateEvaluator(_catalog);
        }

        private PlanCommandContext CreateContext(
            PlanOperation operation,
            FakeHeroTarget target,
            HeroPlanState state,
            FakeGoldService goldService,
            FakeClock clock,
            string peerKey = "peer_1",
            string actorHeroId = "actor_1",
            long expectedRevision = 0,
            DevelopmentPlan submittedPlan = null,
            string rawPlanJson = null,
            IReadOnlyList<string> resetSkillIds = null,
            string quoteId = null,
            bool hasPermission = true)
        {
            return new PlanCommandContext
            {
                PeerKey = peerKey,
                ActorHeroId = actorHeroId,
                TargetHeroId = target.HeroId,
                Operation = operation,
                ExpectedRevision = expectedRevision,
                SubmittedPlan = submittedPlan,
                RawPlanJson = rawPlanJson,
                ResetSkillIds = resetSkillIds ?? Array.Empty<string>(),
                QuoteId = quoteId,
                HasPermission = hasPermission,
                Target = target,
                State = state,
                GoldService = goldService,
                Catalog = _catalog,
                Evaluator = _evaluator,
                Clock = clock
            };
        }

        [Fact]
        public void FreeSave_WithConflictingPerks_SavesDesiredPerkChargesZeroGoldDoesNotClearAndExecutesNonConflictingGoals()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator, unspentAttrPoints: 1, unspentFocusPoints: 1);
            hero.SetSkillValue(FakeGameWorld.SkillOneHanded, 50);
            hero.SetSkillValue(FakeGameWorld.SkillMedicine, 50);
            hero.GrantPerkDirectly(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25)); // conflict with 25_B

            var state = new HeroPlanState { Revision = 0 };
            var gold = new FakeGoldService();
            gold.SetGold("actor_1", 10000);
            var clock = new FakeClock(10.0);
            var processor = new PlanCommandProcessor();

            var draft = new DevelopmentPlan();
            draft.AddAttributeStep(FakeGameWorld.AttrVigor);
            draft.AddFocusStep(FakeGameWorld.SkillMedicine);
            draft.PerkIds.Add(FakeGameWorld.PerkB(FakeGameWorld.SkillOneHanded, 25)); // conflicts with owned 25_A
            draft.PerkIds.Add(FakeGameWorld.PerkA(FakeGameWorld.SkillMedicine, 25));  // non-conflicting

            var outcome = processor.Process(CreateContext(
                PlanOperation.Save,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 0,
                submittedPlan: draft));

            Assert.Equal(PlanStatus.Ok, outcome.Status);
            Assert.True(outcome.StateChanged);
            Assert.Equal(1, state.Revision);
            Assert.NotNull(state.Plan);
            Assert.Contains(FakeGameWorld.PerkB(FakeGameWorld.SkillOneHanded, 25), state.Plan.PerkIds);

            // Zero gold spent, existing alternative perk NOT cleared
            Assert.Empty(gold.Payments);
            Assert.Equal(10000, gold.GetGold("actor_1"));
            Assert.Empty(hero.ClearedSkills);
            Assert.True(hero.HasPerk(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25)));
            Assert.False(hero.HasPerk(FakeGameWorld.PerkB(FakeGameWorld.SkillOneHanded, 25)));

            // Non-conflicting goals executed automatically
            Assert.True(hero.HasPerk(FakeGameWorld.PerkA(FakeGameWorld.SkillMedicine, 25)));
            Assert.Equal(2, hero.GetAttribute(FakeGameWorld.AttrVigor));
            Assert.Equal(1, hero.GetFocus(FakeGameWorld.SkillMedicine));
        }

        [Fact]
        public void Remove_ClearsPlanToNull_PreservesIncrementedRevisionAndHistory_AndBlocksStaleSaves()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator, unspentFocusPoints: 1);
            var state = new HeroPlanState { Revision = 0 };
            var gold = new FakeGoldService();
            var clock = new FakeClock(20.0);
            var processor = new PlanCommandProcessor();

            var plan = new DevelopmentPlan();
            plan.AddFocusStep(FakeGameWorld.SkillOneHanded);

            var saveOutcome = processor.Process(CreateContext(
                PlanOperation.Save,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 0,
                submittedPlan: plan));

            Assert.Equal(PlanStatus.Ok, saveOutcome.Status);
            Assert.Equal(1, state.Revision);
            Assert.Single(state.History);

            var removeOutcome = processor.Process(CreateContext(
                PlanOperation.Remove,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 1));

            Assert.Equal(PlanStatus.Ok, removeOutcome.Status);
            Assert.True(removeOutcome.StateChanged);
            Assert.Null(state.Plan);
            Assert.Equal(2, state.Revision);
            Assert.Single(state.History); // history preserved!

            // Acquired focus was NOT undone
            Assert.Equal(1, hero.GetFocus(FakeGameWorld.SkillOneHanded));

            // Stale Save referencing old revision 1 is blocked
            var staleSave = processor.Process(CreateContext(
                PlanOperation.Save,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 1,
                submittedPlan: plan));

            Assert.Equal(PlanStatus.Stale, staleSave.Status);
            Assert.Equal(PlanMessageCodes.ErrStaleRevision, staleSave.MessageCode);
            Assert.Null(state.Plan);
            Assert.Equal(2, state.Revision);
        }

        [Fact]
        public void PaidResetQuote_SkillsAt100And50_Yield4000And2000_AndSelectingOnlyOneBranchLeavesSecondUntouched()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator);
            hero.SetSkillValue(FakeGameWorld.SkillOneHanded, 100);
            hero.SetSkillValue(FakeGameWorld.SkillBow, 50);
            hero.GrantPerkDirectly(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25));
            hero.GrantPerkDirectly(FakeGameWorld.PerkA(FakeGameWorld.SkillBow, 25));

            var draft = new DevelopmentPlan();
            draft.PerkIds.Add(FakeGameWorld.PerkB(FakeGameWorld.SkillOneHanded, 25));
            draft.PerkIds.Add(FakeGameWorld.PerkB(FakeGameWorld.SkillBow, 25));

            var state = new HeroPlanState { Revision = 0 };
            var gold = new FakeGoldService();
            gold.SetGold("actor_1", 10000);
            var clock = new FakeClock(30.0);
            var processor = new PlanCommandProcessor();

            // Quote both branches: 100*40 = 4000, 50*40 = 2000, total = 6000
            var bothQuote = processor.Process(CreateContext(
                PlanOperation.Quote,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 0,
                submittedPlan: draft,
                resetSkillIds: new[] { FakeGameWorld.SkillOneHanded, FakeGameWorld.SkillBow }));

            Assert.Equal(PlanStatus.Quoted, bothQuote.Status);
            Assert.NotNull(bothQuote.Quote);
            Assert.Equal(2, bothQuote.Quote.Branches.Count);
            Assert.Equal(FakeGameWorld.SkillOneHanded, bothQuote.Quote.Branches[0].SkillId);
            Assert.Equal(4000, bothQuote.Quote.Branches[0].Price);
            Assert.Equal(FakeGameWorld.SkillBow, bothQuote.Quote.Branches[1].SkillId);
            Assert.Equal(2000, bothQuote.Quote.Branches[1].Price);
            Assert.Equal(6000, bothQuote.Quote.TotalCost);
            Assert.Equal(10000, bothQuote.Quote.PayerGoldBefore);
            Assert.Equal(4000, bothQuote.Quote.PayerGoldAfter);
            Assert.True(bothQuote.Quote.HasEnoughGold);

            // Now quote ONLY OneHanded (replaces previous quote for same peer/hero)
            var singleQuote = processor.Process(CreateContext(
                PlanOperation.Quote,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 0,
                submittedPlan: draft,
                resetSkillIds: new[] { FakeGameWorld.SkillOneHanded }));

            Assert.Equal(PlanStatus.Quoted, singleQuote.Status);
            Assert.Single(singleQuote.Quote.Branches);
            Assert.Equal(4000, singleQuote.Quote.TotalCost);

            // Confirm resetting ONLY OneHanded
            var confirm = processor.Process(CreateContext(
                PlanOperation.Confirm,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 0,
                quoteId: singleQuote.QuoteId));

            Assert.Equal(PlanStatus.Ok, confirm.Status);
            Assert.Single(gold.Payments);
            Assert.Equal(4000, gold.TotalPaidGold);
            Assert.Equal(6000, gold.GetGold("actor_1"));

            // OneHanded reset and re-picked to desired 25_B
            Assert.Single(hero.ClearedSkills);
            Assert.Equal(FakeGameWorld.SkillOneHanded, hero.ClearedSkills[0]);
            Assert.False(hero.HasPerk(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25)));
            Assert.True(hero.HasPerk(FakeGameWorld.PerkB(FakeGameWorld.SkillOneHanded, 25)));

            // Bow untouched!
            Assert.True(hero.HasPerk(FakeGameWorld.PerkA(FakeGameWorld.SkillBow, 25)));
            Assert.False(hero.HasPerk(FakeGameWorld.PerkB(FakeGameWorld.SkillBow, 25)));
        }

        [Fact]
        public void InsufficientGold_5999For6000Package_RejectsQuoteAndConfirmWithZeroGoldSpentAndZeroPerksCleared()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator);
            hero.SetSkillValue(FakeGameWorld.SkillOneHanded, 100);
            hero.SetSkillValue(FakeGameWorld.SkillBow, 50);
            hero.GrantPerkDirectly(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25));
            hero.GrantPerkDirectly(FakeGameWorld.PerkA(FakeGameWorld.SkillBow, 25));

            var draft = new DevelopmentPlan();
            draft.PerkIds.Add(FakeGameWorld.PerkB(FakeGameWorld.SkillOneHanded, 25));
            draft.PerkIds.Add(FakeGameWorld.PerkB(FakeGameWorld.SkillBow, 25));

            var state = new HeroPlanState { Revision = 0 };
            var gold = new FakeGoldService();
            gold.SetGold("actor_1", 5999);
            var clock = new FakeClock(40.0);
            var processor = new PlanCommandProcessor();

            var quoteOutcome = processor.Process(CreateContext(
                PlanOperation.Quote,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 0,
                submittedPlan: draft,
                resetSkillIds: new[] { FakeGameWorld.SkillOneHanded, FakeGameWorld.SkillBow }));

            Assert.Equal(PlanStatus.InsufficientGold, quoteOutcome.Status);
            Assert.Equal(PlanMessageCodes.ErrInsufficientGold, quoteOutcome.MessageCode);
            Assert.Equal(6000, quoteOutcome.Quote.TotalCost);
            Assert.Equal(5999, quoteOutcome.Quote.PayerGoldBefore);
            Assert.Equal(-1, quoteOutcome.Quote.PayerGoldAfter);
            Assert.False(quoteOutcome.Quote.HasEnoughGold);

            // Attempting to Confirm anyway is rejected completely
            var confirmOutcome = processor.Process(CreateContext(
                PlanOperation.Confirm,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 0,
                quoteId: quoteOutcome.QuoteId));

            Assert.Equal(PlanStatus.InsufficientGold, confirmOutcome.Status);
            Assert.Empty(gold.Payments);
            Assert.Equal(5999, gold.GetGold("actor_1"));
            Assert.Empty(hero.ClearedSkills);
            Assert.True(hero.HasPerk(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25)));
            Assert.True(hero.HasPerk(FakeGameWorld.PerkA(FakeGameWorld.SkillBow, 25)));
            Assert.Equal(0, state.Revision);

            // Also verify gold dropping AFTER a valid quote rejects Confirm with zero charge
            gold.SetGold("actor_1", 6000);
            var validQuote = processor.Process(CreateContext(
                PlanOperation.Quote,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 0,
                submittedPlan: draft,
                resetSkillIds: new[] { FakeGameWorld.SkillOneHanded, FakeGameWorld.SkillBow }));
            Assert.Equal(PlanStatus.Quoted, validQuote.Status);

            gold.SetGold("actor_1", 5999);
            var confirmAfterSpend = processor.Process(CreateContext(
                PlanOperation.Confirm,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 0,
                quoteId: validQuote.QuoteId));

            Assert.Equal(PlanStatus.InsufficientGold, confirmAfterSpend.Status);
            Assert.Empty(gold.Payments);
            Assert.Equal(5999, gold.GetGold("actor_1"));
            Assert.Empty(hero.ClearedSkills);
        }

        [Fact]
        public void DoubleConfirm_WithSameQuoteId_ReturnsStaleWithZeroSecondCharge()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator);
            hero.SetSkillValue(FakeGameWorld.SkillOneHanded, 100);
            hero.GrantPerkDirectly(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25));

            var draft = new DevelopmentPlan();
            draft.PerkIds.Add(FakeGameWorld.PerkB(FakeGameWorld.SkillOneHanded, 25));

            var state = new HeroPlanState { Revision = 0 };
            var gold = new FakeGoldService();
            gold.SetGold("actor_1", 20000);
            var clock = new FakeClock(50.0);
            var processor = new PlanCommandProcessor();

            var quote = processor.Process(CreateContext(
                PlanOperation.Quote,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 0,
                submittedPlan: draft,
                resetSkillIds: new[] { FakeGameWorld.SkillOneHanded }));
            Assert.Equal(PlanStatus.Quoted, quote.Status);

            var firstConfirm = processor.Process(CreateContext(
                PlanOperation.Confirm,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 0,
                quoteId: quote.QuoteId));
            Assert.Equal(PlanStatus.Ok, firstConfirm.Status);
            Assert.Single(gold.Payments);
            Assert.Equal(4000, gold.TotalPaidGold);

            var secondConfirm = processor.Process(CreateContext(
                PlanOperation.Confirm,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 0,
                quoteId: quote.QuoteId));

            Assert.Equal(PlanStatus.Stale, secondConfirm.Status);
            Assert.Equal(PlanMessageCodes.ErrQuoteNotFoundOrExpired, secondConfirm.MessageCode);
            Assert.Single(gold.Payments);
            Assert.Equal(4000, gold.TotalPaidGold);
            Assert.Equal(16000, gold.GetGold("actor_1"));
        }

        [Fact]
        public void StaleRevisionBetweenQuoteAndConfirm_ReturnsStaleWithZeroCharge()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator);
            hero.SetSkillValue(FakeGameWorld.SkillOneHanded, 100);
            hero.GrantPerkDirectly(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25));

            var draft = new DevelopmentPlan();
            draft.PerkIds.Add(FakeGameWorld.PerkB(FakeGameWorld.SkillOneHanded, 25));

            var state = new HeroPlanState { Revision = 2 };
            var gold = new FakeGoldService();
            gold.SetGold("actor_1", 10000);
            var clock = new FakeClock(60.0);
            var processor = new PlanCommandProcessor();

            var quote = processor.Process(CreateContext(
                PlanOperation.Quote,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 2,
                submittedPlan: draft,
                resetSkillIds: new[] { FakeGameWorld.SkillOneHanded }));
            Assert.Equal(PlanStatus.Quoted, quote.Status);

            // Simulate concurrent modification advancing state.Revision before Confirm
            state.Revision = 3;

            var confirm = processor.Process(CreateContext(
                PlanOperation.Confirm,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 2,
                quoteId: quote.QuoteId));

            Assert.Equal(PlanStatus.Stale, confirm.Status);
            Assert.Equal(PlanMessageCodes.ErrStaleRevision, confirm.MessageCode);
            Assert.Empty(gold.Payments);
            Assert.Empty(hero.ClearedSkills);
            Assert.False(processor.HasPendingQuote("peer_1", hero.HeroId));
        }

        [Fact]
        public void PriceChangeBetweenQuoteAndConfirm_ReturnsRequotedWithUpdatedPriceAndZeroCharge()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator);
            hero.SetSkillValue(FakeGameWorld.SkillOneHanded, 100);
            hero.GrantPerkDirectly(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25));

            var draft = new DevelopmentPlan();
            draft.PerkIds.Add(FakeGameWorld.PerkB(FakeGameWorld.SkillOneHanded, 25));

            var state = new HeroPlanState { Revision = 0 };
            var gold = new FakeGoldService();
            gold.SetGold("actor_1", 10000);
            var clock = new FakeClock(70.0);
            var processor = new PlanCommandProcessor();

            var initialQuote = processor.Process(CreateContext(
                PlanOperation.Quote,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 0,
                submittedPlan: draft,
                resetSkillIds: new[] { FakeGameWorld.SkillOneHanded }));
            Assert.Equal(PlanStatus.Quoted, initialQuote.Status);
            Assert.Equal(4000, initialQuote.Quote.TotalCost);

            // Hero gains 1 skill level between Quote and Confirm -> price rises 4000 -> 4040
            hero.SetSkillValue(FakeGameWorld.SkillOneHanded, 101);

            var confirmStalePrice = processor.Process(CreateContext(
                PlanOperation.Confirm,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 0,
                quoteId: initialQuote.QuoteId));

            Assert.Equal(PlanStatus.Quoted, confirmStalePrice.Status);
            Assert.Equal(PlanMessageCodes.QuoteConditionsChanged, confirmStalePrice.MessageCode);
            Assert.NotEqual(initialQuote.QuoteId, confirmStalePrice.QuoteId);
            Assert.Equal(4040, confirmStalePrice.Quote.TotalCost);
            Assert.Empty(gold.Payments);
            Assert.Empty(hero.ClearedSkills);
            Assert.Equal(0, state.Revision);

            // Confirming the refreshed quote succeeds at the updated 4040 price
            var confirmFresh = processor.Process(CreateContext(
                PlanOperation.Confirm,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 0,
                quoteId: confirmStalePrice.QuoteId));

            Assert.Equal(PlanStatus.Ok, confirmFresh.Status);
            Assert.Single(gold.Payments);
            Assert.Equal(4040, gold.TotalPaidGold);
            Assert.Equal(5960, gold.GetGold("actor_1"));
            Assert.True(hero.HasPerk(FakeGameWorld.PerkB(FakeGameWorld.SkillOneHanded, 25)));
        }

        [Fact]
        public void ActorChangePermissionLossCloseAndInvalidatePeer_RejectConfirmWithZeroCharge()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator);
            hero.SetSkillValue(FakeGameWorld.SkillOneHanded, 100);
            hero.GrantPerkDirectly(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25));

            var draft = new DevelopmentPlan();
            draft.PerkIds.Add(FakeGameWorld.PerkB(FakeGameWorld.SkillOneHanded, 25));

            var state = new HeroPlanState { Revision = 0 };
            var gold = new FakeGoldService();
            gold.SetGold("actor_1", 10000);
            gold.SetGold("actor_2", 10000);
            var clock = new FakeClock(80.0);
            var processor = new PlanCommandProcessor();

            // 1. Actor changes between Quote and Confirm
            var q1 = processor.Process(CreateContext(
                PlanOperation.Quote, hero, state, gold, clock,
                actorHeroId: "actor_1", expectedRevision: 0, submittedPlan: draft,
                resetSkillIds: new[] { FakeGameWorld.SkillOneHanded }));
            Assert.Equal(PlanStatus.Quoted, q1.Status);

            var c1 = processor.Process(CreateContext(
                PlanOperation.Confirm, hero, state, gold, clock,
                actorHeroId: "actor_2", expectedRevision: 0, quoteId: q1.QuoteId));
            Assert.Equal(PlanStatus.Stale, c1.Status);
            Assert.Equal(PlanMessageCodes.ErrQuoteActorChanged, c1.MessageCode);
            Assert.Empty(gold.Payments);

            // 2. HasPermission == false
            var q2 = processor.Process(CreateContext(
                PlanOperation.Quote, hero, state, gold, clock,
                actorHeroId: "actor_1", expectedRevision: 0, submittedPlan: draft,
                resetSkillIds: new[] { FakeGameWorld.SkillOneHanded }));
            var c2 = processor.Process(CreateContext(
                PlanOperation.Confirm, hero, state, gold, clock,
                actorHeroId: "actor_1", expectedRevision: 0, quoteId: q2.QuoteId, hasPermission: false));
            Assert.Equal(PlanStatus.Denied, c2.Status);
            Assert.Equal(PlanMessageCodes.ErrAccessDenied, c2.MessageCode);
            Assert.False(processor.HasPendingQuote("peer_1", hero.HeroId));
            Assert.Empty(gold.Payments);

            // 3. Close invalidates pending quote
            var q3 = processor.Process(CreateContext(
                PlanOperation.Quote, hero, state, gold, clock,
                actorHeroId: "actor_1", expectedRevision: 0, submittedPlan: draft,
                resetSkillIds: new[] { FakeGameWorld.SkillOneHanded }));
            Assert.True(processor.HasPendingQuote("peer_1", hero.HeroId));

            var closeOutcome = processor.Process(CreateContext(
                PlanOperation.Close, hero, state, gold, clock, actorHeroId: "actor_1"));
            Assert.Equal(PlanStatus.Ok, closeOutcome.Status);
            Assert.False(processor.HasPendingQuote("peer_1", hero.HeroId));

            var c3 = processor.Process(CreateContext(
                PlanOperation.Confirm, hero, state, gold, clock,
                actorHeroId: "actor_1", expectedRevision: 0, quoteId: q3.QuoteId));
            Assert.Equal(PlanStatus.Stale, c3.Status);
            Assert.Empty(gold.Payments);

            // 4. InvalidatePeer invalidates pending quote
            var q4 = processor.Process(CreateContext(
                PlanOperation.Quote, hero, state, gold, clock,
                actorHeroId: "actor_1", expectedRevision: 0, submittedPlan: draft,
                resetSkillIds: new[] { FakeGameWorld.SkillOneHanded }));
            Assert.True(processor.HasPendingQuote("peer_1", hero.HeroId));

            processor.InvalidatePeer("peer_1");
            Assert.False(processor.HasPendingQuote("peer_1", hero.HeroId));

            var c4 = processor.Process(CreateContext(
                PlanOperation.Confirm, hero, state, gold, clock,
                actorHeroId: "actor_1", expectedRevision: 0, quoteId: q4.QuoteId));
            Assert.Equal(PlanStatus.Stale, c4.Status);
            Assert.Empty(gold.Payments);
            Assert.Empty(hero.ClearedSkills);
        }

        [Fact]
        public void Confirm_UsesStoredDraftPlan_IgnoringMutatedSubmittedPlanOrRawPlanJson()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator, unspentAttrPoints: 2);
            hero.SetSkillValue(FakeGameWorld.SkillOneHanded, 100);
            hero.GrantPerkDirectly(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25));

            var quotedDraft = new DevelopmentPlan();
            quotedDraft.AddAttributeStep(FakeGameWorld.AttrVigor);
            quotedDraft.PerkIds.Add(FakeGameWorld.PerkB(FakeGameWorld.SkillOneHanded, 25));

            var tamperedPlan = new DevelopmentPlan();
            tamperedPlan.AddAttributeStep(FakeGameWorld.AttrSocial);
            tamperedPlan.AddAttributeStep(FakeGameWorld.AttrSocial);
            tamperedPlan.PerkIds.Add(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25));
            string tamperedJson = HeroPlanJson.SerializePlan(tamperedPlan);

            var state = new HeroPlanState { Revision = 0 };
            var gold = new FakeGoldService();
            gold.SetGold("actor_1", 10000);
            var clock = new FakeClock(90.0);
            var processor = new PlanCommandProcessor();

            var quote = processor.Process(CreateContext(
                PlanOperation.Quote,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 0,
                submittedPlan: quotedDraft,
                resetSkillIds: new[] { FakeGameWorld.SkillOneHanded }));
            Assert.Equal(PlanStatus.Quoted, quote.Status);

            // Attach BOTH mutated SubmittedPlan and RawPlanJson on Confirm — must be ignored!
            var confirm = processor.Process(CreateContext(
                PlanOperation.Confirm,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 0,
                submittedPlan: tamperedPlan,
                rawPlanJson: tamperedJson,
                quoteId: quote.QuoteId));

            Assert.Equal(PlanStatus.Ok, confirm.Status);
            Assert.NotNull(state.Plan);
            Assert.True(quotedDraft.ContentEquals(state.Plan));
            Assert.Equal(2, hero.GetAttribute(FakeGameWorld.AttrVigor));
            Assert.Equal(1, hero.GetAttribute(FakeGameWorld.AttrSocial));
            Assert.True(hero.HasPerk(FakeGameWorld.PerkB(FakeGameWorld.SkillOneHanded, 25)));
        }

        [Fact]
        public void ResettingBonusAttributePerk_DropsUnreachableFuturePerksWithoutCountingFutureBonusPerksOrDroppingSkill()
        {
            // Hero base Endurance = 2, owns Athletics.Durable (+1 Endurance => actual Endurance = 3).
            // Hero Riding skill = 50, focus = 2:
            //   - At Endurance 3, focus 2 -> ceiling = 112 (Riding_100_A IS reachable)
            //   - At Endurance 2, focus 2 -> ceiling = 98  (Riding_100_A is UNREACHABLE!)
            // Hero Crafting skill = 100 (< 175!), focus = 4:
            //   - At Endurance 2, focus 4 -> limit = 130, ceiling = 178 >= 175 (future EnduringSmith stays reachable in plan,
            //     YET must NOT be counted as granting +1 Endurance before Crafting reaches 175!)
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator, unspentAttrPoints: 0, unspentFocusPoints: 0);
            hero.SetAttribute(FakeGameWorld.AttrEndurance, 2);
            hero.SetFocus(FakeGameWorld.SkillRiding, 2);
            hero.SetFocus(FakeGameWorld.SkillCrafting, 4);
            hero.SetSkillValue(FakeGameWorld.SkillAthletics, 200);
            hero.SetSkillValue(FakeGameWorld.SkillRiding, 50);
            hero.SetSkillValue(FakeGameWorld.SkillCrafting, 100);
            hero.GrantPerkDirectly(FakeGameWorld.PerkAthleticsDurable); // Endurance 2 -> 3

            Assert.Equal(3, hero.GetAttribute(FakeGameWorld.AttrEndurance));

            var draft = new DevelopmentPlan();
            // Switch Athletics 175 from Durable -> Athletics_175_B (losing Durable's +1 Endurance)
            draft.PerkIds.Add(FakeGameWorld.PerkB(FakeGameWorld.SkillAthletics, 175));
            // Future unattained bonus perk (Crafting=100 < 175) — MUST NOT offset lost Endurance!
            draft.PerkIds.Add(FakeGameWorld.PerkEnduringSmith);
            // Riding 100 depends on Endurance=3; must be dropped when Endurance drops to 2!
            draft.PerkIds.Add(FakeGameWorld.PerkA(FakeGameWorld.SkillRiding, 100));

            var state = new HeroPlanState { Revision = 0 };
            var gold = new FakeGoldService();
            gold.SetGold("actor_1", 20000);
            var clock = new FakeClock(100.0);
            var processor = new PlanCommandProcessor();

            var quote = processor.Process(CreateContext(
                PlanOperation.Quote,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 0,
                submittedPlan: draft,
                resetSkillIds: new[] { FakeGameWorld.SkillAthletics }));

            Assert.Equal(PlanStatus.Quoted, quote.Status);
            Assert.Equal(8000, quote.Quote.TotalCost); // 200 * 40
            var branch = Assert.Single(quote.Quote.Branches);
            var removedBonus = Assert.Single(branch.RemovedBonuses);
            Assert.Equal((int)PerkBonusKind.Attribute, removedBonus.Kind);
            Assert.Equal(FakeGameWorld.AttrEndurance, removedBonus.TargetId);
            Assert.Equal(1, removedBonus.Delta);
            Assert.Empty(branch.RegainedBonuses);

            // Riding_100_A dropped; future EnduringSmith kept in plan but NOT counted for Riding's ceiling
            Assert.Single(quote.Quote.DroppedPerkIds);
            Assert.Equal(FakeGameWorld.PerkA(FakeGameWorld.SkillRiding, 100), quote.Quote.DroppedPerkIds[0]);
            Assert.DoesNotContain(FakeGameWorld.PerkA(FakeGameWorld.SkillRiding, 100), quote.Quote.AdjustedPlan.PerkIds);
            Assert.Contains(FakeGameWorld.PerkEnduringSmith, quote.Quote.AdjustedPlan.PerkIds);
            Assert.Contains(FakeGameWorld.PerkB(FakeGameWorld.SkillAthletics, 175), quote.Quote.AdjustedPlan.PerkIds);

            // Confirm executes reset
            var confirm = processor.Process(CreateContext(
                PlanOperation.Confirm,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 0,
                quoteId: quote.QuoteId));

            Assert.Equal(PlanStatus.Ok, confirm.Status);
            Assert.Equal(2, hero.GetAttribute(FakeGameWorld.AttrEndurance));
            Assert.Equal(200, hero.GetSkillValue(FakeGameWorld.SkillAthletics)); // NEVER drops skill value!
            Assert.Equal(0, hero.UnspentAttributePoints); // NEVER manually refunds points!
            Assert.Equal(0, hero.UnspentFocusPoints);
            Assert.True(hero.HasPerk(FakeGameWorld.PerkB(FakeGameWorld.SkillAthletics, 175)));
            Assert.False(hero.HasPerk(FakeGameWorld.PerkAthleticsDurable));
            Assert.DoesNotContain(FakeGameWorld.PerkA(FakeGameWorld.SkillRiding, 100), state.Plan.PerkIds);
        }

        [Fact]
        public void ResettingWeaponMasterSmithFocusBonus_DropsUnreachableOneHandedAndTwoHandedPerksWithoutDroppingSkill()
        {
            // Hero base Vigor = 2, OneHanded focus = 1, TwoHanded focus = 1.
            // Owns Crafting.WeaponMasterSmith (+1 OneHanded & +1 TwoHanded focus -> focus 2 each).
            // At Vigor=2, focus=2 -> ceiling = 98 (tier 75 perks ARE reachable).
            // At Vigor=2, focus=1 -> ceiling = 58 (tier 75 perks are UNREACHABLE!).
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator, unspentAttrPoints: 0, unspentFocusPoints: 0);
            hero.SetAttribute(FakeGameWorld.AttrVigor, 2);
            hero.SetFocus(FakeGameWorld.SkillOneHanded, 1);
            hero.SetFocus(FakeGameWorld.SkillTwoHanded, 1);
            hero.SetSkillValue(FakeGameWorld.SkillCrafting, 200);
            hero.SetSkillValue(FakeGameWorld.SkillOneHanded, 50);
            hero.SetSkillValue(FakeGameWorld.SkillTwoHanded, 50);
            hero.GrantPerkDirectly(FakeGameWorld.PerkWeaponMasterSmith);

            Assert.Equal(2, hero.GetFocus(FakeGameWorld.SkillOneHanded));
            Assert.Equal(2, hero.GetFocus(FakeGameWorld.SkillTwoHanded));

            // Switch Crafting 175 from WeaponMasterSmith -> EnduringSmith (+1 Endurance)
            var draft = new DevelopmentPlan();
            draft.PerkIds.Add(FakeGameWorld.PerkEnduringSmith);
            draft.PerkIds.Add(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 75));
            draft.PerkIds.Add(FakeGameWorld.PerkA(FakeGameWorld.SkillTwoHanded, 75));

            var state = new HeroPlanState { Revision = 0 };
            var gold = new FakeGoldService();
            gold.SetGold("actor_1", 20000);
            var clock = new FakeClock(110.0);
            var processor = new PlanCommandProcessor();

            var quote = processor.Process(CreateContext(
                PlanOperation.Quote,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 0,
                submittedPlan: draft,
                resetSkillIds: new[] { FakeGameWorld.SkillCrafting }));

            Assert.Equal(PlanStatus.Quoted, quote.Status);
            var branch = Assert.Single(quote.Quote.Branches);
            Assert.Equal(2, branch.RemovedBonuses.Count);
            Assert.Single(branch.RegainedBonuses);
            Assert.Equal(FakeGameWorld.AttrEndurance, branch.RegainedBonuses[0].TargetId);

            // Both OneHanded_75_A and TwoHanded_75_A dropped when focus bonuses are stripped!
            Assert.Equal(2, quote.Quote.DroppedPerkIds.Count);
            Assert.Contains(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 75), quote.Quote.DroppedPerkIds);
            Assert.Contains(FakeGameWorld.PerkA(FakeGameWorld.SkillTwoHanded, 75), quote.Quote.DroppedPerkIds);
            Assert.DoesNotContain(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 75), quote.Quote.AdjustedPlan.PerkIds);
            Assert.DoesNotContain(FakeGameWorld.PerkA(FakeGameWorld.SkillTwoHanded, 75), quote.Quote.AdjustedPlan.PerkIds);

            var confirm = processor.Process(CreateContext(
                PlanOperation.Confirm,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 0,
                quoteId: quote.QuoteId));

            Assert.Equal(PlanStatus.Ok, confirm.Status);
            Assert.Equal(1, hero.GetFocus(FakeGameWorld.SkillOneHanded));
            Assert.Equal(1, hero.GetFocus(FakeGameWorld.SkillTwoHanded));
            Assert.Equal(2, hero.GetAttribute(FakeGameWorld.AttrEndurance)); // EnduringSmith regained on single post-reset pass
            Assert.Equal(200, hero.GetSkillValue(FakeGameWorld.SkillCrafting));
            Assert.Equal(50, hero.GetSkillValue(FakeGameWorld.SkillOneHanded));
            Assert.Equal(50, hero.GetSkillValue(FakeGameWorld.SkillTwoHanded));
            Assert.Equal(0, hero.UnspentFocusPoints);
            Assert.Equal(0, hero.UnspentAttributePoints);
            Assert.Single(gold.Payments);
        }

        [Fact]
        public void ResettingBranchThatReselectsAlreadyUnlockedBonusPerk_PreservesReachabilityClampsToMaxAndReappliesWithZeroSecondCharge()
        {
            // Hero has Crafting = 200, Endurance = 2 (+1 from EnduringSmith => 3), Vigor = 10 (at MaxAttribute),
            // owns Crafting_25_A (conflict), VigorousSmith (+1 Vigor clamped to 10), and EnduringSmith (+1 Endurance -> 3).
            // Hero plans Riding_100_A (needs Endurance=3 at focus=2) AND switches Crafting_25_A -> Crafting_25_B
            // while KEEPING both already-unlocked bonus perks (VigorousSmith & EnduringSmith).
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator);
            hero.SetAttribute(FakeGameWorld.AttrEndurance, 2);
            hero.SetAttribute(FakeGameWorld.AttrVigor, 10);
            hero.SetFocus(FakeGameWorld.SkillRiding, 2);
            hero.SetSkillValue(FakeGameWorld.SkillCrafting, 200);
            hero.SetSkillValue(FakeGameWorld.SkillRiding, 50);
            hero.GrantPerkDirectly(FakeGameWorld.PerkA(FakeGameWorld.SkillCrafting, 25));
            hero.GrantPerkDirectly(FakeGameWorld.PerkVigorousSmith);  // Vigor clamped to MaxAttribute (10)
            hero.GrantPerkDirectly(FakeGameWorld.PerkEnduringSmith);  // Endurance 2 -> 3

            Assert.Equal(10, hero.GetAttribute(FakeGameWorld.AttrVigor));
            Assert.Equal(3, hero.GetAttribute(FakeGameWorld.AttrEndurance));

            var draft = new DevelopmentPlan();
            draft.PerkIds.Add(FakeGameWorld.PerkB(FakeGameWorld.SkillCrafting, 25));
            draft.PerkIds.Add(FakeGameWorld.PerkVigorousSmith);
            draft.PerkIds.Add(FakeGameWorld.PerkEnduringSmith);
            draft.PerkIds.Add(FakeGameWorld.PerkA(FakeGameWorld.SkillRiding, 100));

            var state = new HeroPlanState { Revision = 0 };
            var gold = new FakeGoldService();
            gold.SetGold("actor_1", 20000);
            var clock = new FakeClock(120.0);
            var processor = new PlanCommandProcessor();

            var quote = processor.Process(CreateContext(
                PlanOperation.Quote,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 0,
                submittedPlan: draft,
                resetSkillIds: new[] { FakeGameWorld.SkillCrafting }));

            Assert.Equal(PlanStatus.Quoted, quote.Status);
            Assert.Empty(quote.Quote.DroppedPerkIds); // Riding_100_A stays reachable because EnduringSmith is regained!
            Assert.Contains(FakeGameWorld.PerkA(FakeGameWorld.SkillRiding, 100), quote.Quote.AdjustedPlan.PerkIds);

            var branch = Assert.Single(quote.Quote.Branches);
            Assert.Equal(2, branch.RemovedBonuses.Count);
            Assert.Equal(2, branch.RegainedBonuses.Count);

            var confirm = processor.Process(CreateContext(
                PlanOperation.Confirm,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 0,
                quoteId: quote.QuoteId));

            Assert.Equal(PlanStatus.Ok, confirm.Status);
            // Single gold charge only (200 * 40 = 8000)
            Assert.Single(gold.Payments);
            Assert.Equal(8000, gold.TotalPaidGold);
            // All three Crafting perks re-applied during the single post-reset ExecutePlan pass!
            Assert.True(hero.HasPerk(FakeGameWorld.PerkB(FakeGameWorld.SkillCrafting, 25)));
            Assert.True(hero.HasPerk(FakeGameWorld.PerkVigorousSmith));
            Assert.True(hero.HasPerk(FakeGameWorld.PerkEnduringSmith));
            Assert.Equal(3, hero.GetAttribute(FakeGameWorld.AttrEndurance));
            Assert.Equal(10, hero.GetAttribute(FakeGameWorld.AttrVigor)); // clamped to MaxAttribute!
        }

        [Fact]
        public void PartialFailureMidBatch_StopsImmediatelyNoRetryNoFakeRollbackAndReportsExactCompletedSkillsAndPaidGold()
        {
            // Three branches in catalog display order: OneHanded (0), Bow (2), Medicine (8)
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator);
            hero.SetSkillValue(FakeGameWorld.SkillOneHanded, 100); // 4000
            hero.SetSkillValue(FakeGameWorld.SkillBow, 50);        // 2000
            hero.SetSkillValue(FakeGameWorld.SkillMedicine, 25);   // 1000
            hero.GrantPerkDirectly(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25));
            hero.GrantPerkDirectly(FakeGameWorld.PerkA(FakeGameWorld.SkillBow, 25));
            hero.GrantPerkDirectly(FakeGameWorld.PerkA(FakeGameWorld.SkillMedicine, 25));

            var draft = new DevelopmentPlan();
            draft.PerkIds.Add(FakeGameWorld.PerkB(FakeGameWorld.SkillOneHanded, 25));
            draft.PerkIds.Add(FakeGameWorld.PerkB(FakeGameWorld.SkillBow, 25));
            draft.PerkIds.Add(FakeGameWorld.PerkB(FakeGameWorld.SkillMedicine, 25));

            var state = new HeroPlanState { Revision = 0 };
            var gold = new FakeGoldService();
            gold.SetGold("actor_1", 20000);
            var clock = new FakeClock(130.0);
            var processor = new PlanCommandProcessor();

            var quote = processor.Process(CreateContext(
                PlanOperation.Quote,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 0,
                submittedPlan: draft,
                resetSkillIds: new[] { FakeGameWorld.SkillOneHanded, FakeGameWorld.SkillBow, FakeGameWorld.SkillMedicine }));

            Assert.Equal(PlanStatus.Quoted, quote.Status);
            Assert.Equal(7000, quote.Quote.TotalCost);

            // Inject throw on branch 2 (Bow) during ClearPerksForSkill
            hero.ThrowOnClearSkills.Add(FakeGameWorld.SkillBow);

            var confirm = processor.Process(CreateContext(
                PlanOperation.Confirm,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 0,
                quoteId: quote.QuoteId));

            Assert.Equal(PlanStatus.Failed, confirm.Status);
            Assert.Equal(PlanMessageCodes.ErrResetExecutionFailed, confirm.MessageCode);
            Assert.True(confirm.StateChanged);
            Assert.Equal(1, state.Revision);
            Assert.NotNull(confirm.Quote.ExecutionResult);

            // Branch 1 (OneHanded) completed; branch 2 (Bow) threw after payment; branch 3 (Medicine) NEVER touched!
            Assert.Single(confirm.Quote.ExecutionResult.CompletedSkillIds);
            Assert.Equal(FakeGameWorld.SkillOneHanded, confirm.Quote.ExecutionResult.CompletedSkillIds[0]);
            Assert.Equal(FakeGameWorld.SkillBow, confirm.Quote.ExecutionResult.FailedSkillId);
            Assert.Equal(6000, confirm.Quote.ExecutionResult.PaidGold); // 4000 (OneHanded) + 2000 (Bow)
            Assert.Equal(6000, gold.TotalPaidGold);
            Assert.Equal(14000, gold.GetGold("actor_1"));

            // No fake rollback: OneHanded stays cleared, Bow and Medicine keep their owned perks
            Assert.Single(hero.ClearedSkills);
            Assert.Equal(FakeGameWorld.SkillOneHanded, hero.ClearedSkills[0]);
            Assert.False(hero.HasPerk(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25)));
            Assert.True(hero.HasPerk(FakeGameWorld.PerkA(FakeGameWorld.SkillBow, 25)));
            Assert.True(hero.HasPerk(FakeGameWorld.PerkA(FakeGameWorld.SkillMedicine, 25)));
        }

        [Fact]
        public void SubsequentSingleBranchResetFromNormalScreen_FallsBackToActivePlanAndResetsOnlySelectedBranch()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator);
            hero.SetSkillValue(FakeGameWorld.SkillOneHanded, 100);
            hero.SetSkillValue(FakeGameWorld.SkillBow, 50);
            hero.GrantPerkDirectly(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25));
            hero.GrantPerkDirectly(FakeGameWorld.PerkA(FakeGameWorld.SkillBow, 25));

            var state = new HeroPlanState { Revision = 0 };
            var gold = new FakeGoldService();
            gold.SetGold("actor_1", 10000);
            var clock = new FakeClock(140.0);
            var processor = new PlanCommandProcessor();

            // Step 1: Free Save with conflicts in both OneHanded and Bow
            var plan = new DevelopmentPlan();
            plan.PerkIds.Add(FakeGameWorld.PerkB(FakeGameWorld.SkillOneHanded, 25));
            plan.PerkIds.Add(FakeGameWorld.PerkB(FakeGameWorld.SkillBow, 25));

            var freeSave = processor.Process(CreateContext(
                PlanOperation.Save,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 0,
                submittedPlan: plan));
            Assert.Equal(PlanStatus.Ok, freeSave.Status);
            Assert.Equal(1, state.Revision);
            Assert.Empty(gold.Payments);

            // Step 2: Later from normal screen, click "Reset branch" for Bow only (SubmittedPlan == null, RawPlanJson == null)
            var branchQuote = processor.Process(CreateContext(
                PlanOperation.Quote,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 1,
                submittedPlan: null,
                rawPlanJson: null,
                resetSkillIds: new[] { FakeGameWorld.SkillBow }));

            Assert.Equal(PlanStatus.Quoted, branchQuote.Status);
            Assert.Single(branchQuote.Quote.Branches);
            Assert.Equal(FakeGameWorld.SkillBow, branchQuote.Quote.Branches[0].SkillId);
            Assert.Equal(2000, branchQuote.Quote.TotalCost);

            var branchConfirm = processor.Process(CreateContext(
                PlanOperation.Confirm,
                hero,
                state,
                gold,
                clock,
                expectedRevision: 1,
                quoteId: branchQuote.QuoteId));

            Assert.Equal(PlanStatus.Ok, branchConfirm.Status);
            Assert.Equal(2, state.Revision);
            Assert.Single(gold.Payments);
            Assert.Equal(2000, gold.TotalPaidGold);

            // Bow was reset and immediately filled with desired Bow_25_B
            Assert.False(hero.HasPerk(FakeGameWorld.PerkA(FakeGameWorld.SkillBow, 25)));
            Assert.True(hero.HasPerk(FakeGameWorld.PerkB(FakeGameWorld.SkillBow, 25)));

            // OneHanded stayed untouched with its original owned perk, while plan still remembers OneHanded_25_B
            Assert.True(hero.HasPerk(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25)));
            Assert.Contains(FakeGameWorld.PerkB(FakeGameWorld.SkillOneHanded, 25), state.Plan.PerkIds);
        }

        [Fact]
        public void ExternalVanillaPerkReset_AutomaticallyRepicksPlannedPerksWithZeroPayment()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator);
            hero.SetSkillValue(FakeGameWorld.SkillOneHanded, 80);

            var plan = new DevelopmentPlan();
            plan.PerkIds.Add(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25));
            plan.PerkIds.Add(FakeGameWorld.PerkB(FakeGameWorld.SkillOneHanded, 75));

            var state = new HeroPlanState { Revision = 1, Plan = plan };
            var gold = new FakeGoldService();
            gold.SetGold("actor_1", 5000);
            var clock = new FakeClock(150.0);

            // Initial execution picks both perks
            var firstPass = AuthoritativePlanEngine.ExecutePlan(hero, state, _catalog, _evaluator, clock);
            Assert.Equal(2, firstPass.ActionsApplied);
            Assert.True(hero.HasPerk(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25)));
            Assert.True(hero.HasPerk(FakeGameWorld.PerkB(FakeGameWorld.SkillOneHanded, 75)));

            // Simulate external vanilla arena master reset outside HeroPlanner
            hero.ClearPerksForSkill(FakeGameWorld.SkillOneHanded);
            Assert.False(hero.HasPerk(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25)));
            Assert.False(hero.HasPerk(FakeGameWorld.PerkB(FakeGameWorld.SkillOneHanded, 75)));

            // Next authoritative pass automatically re-picks planned perks with ZERO gold paid
            clock.Advance(1.0);
            var repickPass = AuthoritativePlanEngine.ExecutePlan(hero, state, _catalog, _evaluator, clock);

            Assert.True(repickPass.AnyChange);
            Assert.Equal(2, repickPass.ActionsApplied);
            Assert.Null(repickPass.ErrorCode);
            Assert.True(hero.HasPerk(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25)));
            Assert.True(hero.HasPerk(FakeGameWorld.PerkB(FakeGameWorld.SkillOneHanded, 75)));
            Assert.Empty(gold.Payments);
            Assert.Equal(5000, gold.GetGold("actor_1"));
        }

        [Fact]
        public void FindConflicts_OnlyFlagsOwnedAlternativePerks_NotMissingLockedOrSurplusStats()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator);
            hero.SetAttribute(FakeGameWorld.AttrVigor, 6);        // exceeds plan target 2 (surplus, NOT a conflict)
            hero.SetFocus(FakeGameWorld.SkillOneHanded, 4);       // exceeds plan target 1 (surplus, NOT a conflict)
            hero.SetSkillValue(FakeGameWorld.SkillOneHanded, 40); // perk 75 is still locked (NOT a conflict)
            hero.GrantPerkDirectly(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25)); // matches alternative of 25_B -> CONFLICT

            var plan = new DevelopmentPlan();
            plan.AddAttributeStep(FakeGameWorld.AttrVigor);
            plan.AddFocusStep(FakeGameWorld.SkillOneHanded);
            plan.PerkIds.Add(FakeGameWorld.PerkB(FakeGameWorld.SkillOneHanded, 25)); // conflict!
            plan.PerkIds.Add(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 75)); // locked -> not a conflict
            plan.PerkIds.Add(FakeGameWorld.PerkA(FakeGameWorld.SkillBow, 25));       // missing/unowned -> not a conflict

            var conflicts = ResetQuoteCalculator.FindConflicts(hero.GetSnapshot(), plan, _catalog);

            var group = Assert.Single(conflicts);
            Assert.Equal(FakeGameWorld.SkillOneHanded, group.SkillId);
            var conflict = Assert.Single(group.Conflicts);
            Assert.Equal(FakeGameWorld.PerkB(FakeGameWorld.SkillOneHanded, 25), conflict.DesiredPerkId);
            Assert.Equal(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25), conflict.OwnedAlternativePerkId);
        }

        [Fact]
        public void SavedPlanWithUnknownIds_ReadSurfacesUnknownIdsAndExecutePlanRefusesSpendsWithoutFuzzyReplacement()
        {
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator, unspentAttrPoints: 3, unspentFocusPoints: 3);
            hero.SetSkillValue(FakeGameWorld.SkillOneHanded, 50);

            var legacyPlan = new DevelopmentPlan();
            legacyPlan.AddAttributeStep("Vigorr"); // typo/removed mod ID — must NOT be fuzzy-replaced with Vigor
            legacyPlan.AddFocusStep(FakeGameWorld.SkillOneHanded);
            legacyPlan.PerkIds.Add("RemovedModPerk_1");

            var state = new HeroPlanState { Revision = 4, Plan = legacyPlan };
            var gold = new FakeGoldService();
            var clock = new FakeClock(160.0);
            var processor = new PlanCommandProcessor();

            var readOutcome = processor.Process(CreateContext(
                PlanOperation.Read,
                hero,
                state,
                gold,
                clock));

            Assert.Equal(PlanStatus.Ok, readOutcome.Status);
            Assert.Equal(PlanMessageCodes.ErrPlanHasUnknownIds, readOutcome.MessageCode);
            Assert.Contains("Vigorr", readOutcome.StateMessage.UnknownIds);
            Assert.Contains("RemovedModPerk_1", readOutcome.StateMessage.UnknownIds);

            var execResult = AuthoritativePlanEngine.ExecutePlan(hero, state, _catalog, _evaluator, clock);
            Assert.False(execResult.AnyChange);
            Assert.Equal(0, execResult.ActionsApplied);
            Assert.Equal(PlanMessageCodes.ErrPlanHasUnknownIds, execResult.ErrorCode);
            Assert.Contains("Vigorr", execResult.UnknownIds);
            Assert.Contains("RemovedModPerk_1", execResult.UnknownIds);
            Assert.Equal(3, hero.UnspentAttributePoints);
            Assert.Equal(3, hero.UnspentFocusPoints);
        }
    }
}
