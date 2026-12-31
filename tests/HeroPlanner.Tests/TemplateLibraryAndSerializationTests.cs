using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using HeroPlanner.Core.Calculation;
using HeroPlanner.Core.Library;
using HeroPlanner.Core.Models;
using HeroPlanner.Core.Serialization;
using HeroPlanner.Core.Services;
using HeroPlanner.Tests.TestFixtures;
using Xunit;

namespace HeroPlanner.Tests
{
    public sealed class TemplateLibraryAndSerializationTests : IDisposable
    {
        private readonly GameCatalog _catalog;
        private readonly DefaultLearningRateEvaluator _evaluator;
        private readonly string _tempRoot;

        public TemplateLibraryAndSerializationTests()
        {
            _catalog = FakeGameWorld.CreateCatalog();
            _evaluator = new DefaultLearningRateEvaluator(_catalog);
            _tempRoot = Path.Combine(Path.GetTempPath(), "HeroPlannerTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_tempRoot))
                {
                    Directory.Delete(_tempRoot, recursive: true);
                }
            }
            catch
            {
                // Best-effort temp cleanup.
            }
        }

        private string CreateSubDir(string name)
        {
            string dir = Path.Combine(_tempRoot, name + "_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            return dir;
        }

        [Fact]
        public void HeroPlanState_RoundTripSerialization_PreservesNormalAndNullPlanStates()
        {
            var plan = new DevelopmentPlan
            {
                FocusMode = SpendMode.Smart,
                AttributeMode = SpendMode.Ordered
            };
            plan.AddAttributeStep(FakeGameWorld.AttrVigor);
            plan.AddAttributeStep(FakeGameWorld.AttrEndurance);
            plan.AddFocusStep(FakeGameWorld.SkillOneHanded);
            plan.AddFocusStep(FakeGameWorld.SkillMedicine);
            plan.AddFocusStep(FakeGameWorld.SkillOneHanded);
            plan.PerkIds.Add(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25));
            plan.PerkIds.Add(FakeGameWorld.PerkVigorousSmith);

            var state = new HeroPlanState
            {
                Revision = 12,
                Plan = plan
            };
            state.AddHistoryEntry(new PlanHistoryEntry
            {
                TimestampHours = 123.5,
                ActionKind = HistoryActionKind.Focus,
                TargetId = FakeGameWorld.SkillOneHanded,
                BeforeValue = 1,
                AfterValue = 2,
                ReasonCode = HistoryReasonCode.SmartLowestFactor,
                MetricOrPrice = 0.85
            });
            state.AddHistoryEntry(new PlanHistoryEntry
            {
                TimestampHours = 130.0,
                ActionKind = HistoryActionKind.ResetBranch,
                TargetId = FakeGameWorld.SkillBow,
                BeforeValue = 3,
                AfterValue = 0,
                ReasonCode = HistoryReasonCode.ConfirmedReset,
                MetricOrPrice = 4000.0
            });

            string json = HeroPlanJson.SerializeHeroState(state);
            var restored = HeroPlanJson.DeserializeHeroState(json);

            Assert.False(restored.IsCorrupted);
            Assert.Null(restored.RawCorruptedJson);
            Assert.Equal(12, restored.Revision);
            Assert.NotNull(restored.Plan);
            Assert.True(state.Plan.ContentEquals(restored.Plan));
            Assert.Equal(SpendMode.Smart, restored.Plan.FocusMode);
            Assert.Equal(SpendMode.Ordered, restored.Plan.AttributeMode);
            Assert.Equal(2, restored.History.Count);
            Assert.Equal(123.5, restored.History[0].TimestampHours, precision: 4);
            Assert.Equal(HistoryActionKind.Focus, restored.History[0].ActionKind);
            Assert.Equal(FakeGameWorld.SkillOneHanded, restored.History[0].TargetId);
            Assert.Equal(0.85, restored.History[0].MetricOrPrice, precision: 4);
            Assert.Equal(HistoryActionKind.ResetBranch, restored.History[1].ActionKind);
            Assert.Equal(4000.0, restored.History[1].MetricOrPrice, precision: 4);

            // Removed plan (Plan == null) preserves Revision and History
            state.Plan = null;
            state.Revision = 13;
            string removedJson = HeroPlanJson.SerializeHeroState(state);
            var restoredRemoved = HeroPlanJson.DeserializeHeroState(removedJson);

            Assert.False(restoredRemoved.IsCorrupted);
            Assert.Equal(13, restoredRemoved.Revision);
            Assert.Null(restoredRemoved.Plan);
            Assert.Equal(2, restoredRemoved.History.Count);
        }

        [Theory]
        [InlineData("{not valid json!!!")]
        [InlineData("{\"version\":99,\"revision\":7,\"plan\":null,\"history\":[]}")]
        [InlineData("{\"version\":1,\"revision\":1,\"plan\":{\"focusMode\":999,\"attributeMode\":0,\"focusSteps\":[],\"attributeSteps\":[],\"perkIds\":[]},\"history\":[]}")]
        public void HeroPlanState_CorruptedOrUnknownVersion_PreservesRawJsonVerbatimAndExecutesNoSpends(string rawPayload)
        {
            var state = HeroPlanJson.DeserializeHeroState(rawPayload);

            Assert.True(state.IsCorrupted);
            Assert.Equal(rawPayload, state.RawCorruptedJson);
            Assert.Null(state.Plan);

            // Re-serializing preserves raw payload verbatim without data loss
            string reserialized = HeroPlanJson.SerializeHeroState(state);
            Assert.Equal(rawPayload, reserialized);

            // Engine does NOT execute spends against corrupted state
            var hero = FakeGameWorld.CreateHero(_catalog, _evaluator, unspentAttrPoints: 5, unspentFocusPoints: 5);
            var execResult = AuthoritativePlanEngine.ExecutePlan(hero, state, _catalog, _evaluator, new FakeClock());
            Assert.False(execResult.AnyChange);
            Assert.Equal(0, execResult.ActionsApplied);
            Assert.Equal(5, hero.UnspentAttributePoints);
            Assert.Equal(5, hero.UnspentFocusPoints);
        }

        [Fact]
        public void ExportAndImport_FullBuildAndSingleSkillBranch_RoundTripCleanly()
        {
            var sourceLib = new TemplateLibrary(CreateSubDir("export_src"));
            var targetLib = new TemplateLibrary(CreateSubDir("import_dst"));

            var buildPlan = new DevelopmentPlan
            {
                FocusMode = SpendMode.Smart,
                AttributeMode = SpendMode.Ordered
            };
            buildPlan.AddAttributeStep(FakeGameWorld.AttrVigor);
            buildPlan.AddAttributeStep(FakeGameWorld.AttrEndurance);
            buildPlan.AddFocusStep(FakeGameWorld.SkillOneHanded);
            buildPlan.AddFocusStep(FakeGameWorld.SkillAthletics);
            buildPlan.PerkIds.Add(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25));
            buildPlan.PerkIds.Add(FakeGameWorld.PerkAthleticsStrong);

            var buildSave = sourceLib.SaveTemplate(new TemplateEntry
            {
                Kind = TemplateKind.Build,
                Name = "Melee Vanguard",
                SkillId = string.Empty,
                Plan = buildPlan
            }, _catalog);
            Assert.True(buildSave.IsSuccess);

            var branchPlan = new DevelopmentPlan();
            branchPlan.PerkIds.Add(FakeGameWorld.PerkA(FakeGameWorld.SkillBow, 25));
            branchPlan.PerkIds.Add(FakeGameWorld.PerkB(FakeGameWorld.SkillBow, 50));

            var branchSave = sourceLib.SaveTemplate(new TemplateEntry
            {
                Kind = TemplateKind.Branch,
                Name = "Bow Sniper Branch",
                SkillId = FakeGameWorld.SkillBow,
                Plan = branchPlan
            }, _catalog);
            Assert.True(branchSave.IsSuccess);

            var buildExport = sourceLib.ExportEntryById(buildSave.Entry.Id);
            var branchExport = sourceLib.ExportEntryById(branchSave.Entry.Id);

            Assert.True(buildExport.IsSuccess);
            Assert.True(branchExport.IsSuccess);
            Assert.True(File.Exists(buildExport.FilePath));
            Assert.True(File.Exists(branchExport.FilePath));
            Assert.Equal(2, sourceLib.ListExportFiles().Count);

            // Verify exported exchange JSON structure (numeric modes, exact kind/skillId, no hero/history data)
            string buildJson = File.ReadAllText(buildExport.FilePath, Encoding.UTF8);
            Assert.True(HeroPlanJson.TryDeserializeTemplateExchange(buildJson, out var buildDto));
            Assert.Equal(1, buildDto.Version);
            Assert.Equal("build", buildDto.Kind);
            Assert.Equal(string.Empty, buildDto.SkillId);
            Assert.Equal((int)SpendMode.Smart, buildDto.Plan.FocusMode);
            Assert.Equal((int)SpendMode.Ordered, buildDto.Plan.AttributeMode);
            Assert.DoesNotContain("history", buildJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("heroId", buildJson, StringComparison.OrdinalIgnoreCase);

            string branchJson = File.ReadAllText(branchExport.FilePath, Encoding.UTF8);
            Assert.True(HeroPlanJson.TryDeserializeTemplateExchange(branchJson, out var branchDto));
            Assert.Equal(1, branchDto.Version);
            Assert.Equal("branch", branchDto.Kind);
            Assert.Equal(FakeGameWorld.SkillBow, branchDto.SkillId);
            Assert.Empty(branchDto.Plan.AttributeSteps);
            Assert.Empty(branchDto.Plan.FocusSteps);

            // Copy into target Import directory to also verify ListImportFiles
            targetLib.EnsureDirectories();
            string importBuildPath = Path.Combine(targetLib.ImportDirectory, Path.GetFileName(buildExport.FilePath));
            string importBranchPath = Path.Combine(targetLib.ImportDirectory, Path.GetFileName(branchExport.FilePath));
            File.Copy(buildExport.FilePath, importBuildPath);
            File.Copy(branchExport.FilePath, importBranchPath);
            Assert.Equal(2, targetLib.ListImportFiles().Count);

            var importedBuild = targetLib.ImportFile(importBuildPath, _catalog);
            var importedBranch = targetLib.ImportFile(importBranchPath, _catalog);

            Assert.True(importedBuild.IsSuccess);
            Assert.True(importedBranch.IsSuccess);

            // Reload from disk to prove persistence
            var reloaded = new TemplateLibrary(targetLib.RootDirectory);
            Assert.True(reloaded.Load().IsSuccess);

            var builds = reloaded.GetBuilds();
            var branches = reloaded.GetBranches(FakeGameWorld.SkillBow);

            Assert.Single(builds);
            Assert.Equal("Melee Vanguard", builds[0].Name);
            Assert.Equal(string.Empty, builds[0].SkillId);
            Assert.True(buildPlan.ContentEquals(builds[0].Plan));

            Assert.Single(branches);
            Assert.Equal("Bow Sniper Branch", branches[0].Name);
            Assert.Equal(FakeGameWorld.SkillBow, branches[0].SkillId);
            Assert.True(branchPlan.ContentEquals(branches[0].Plan));
        }

        [Fact]
        public void Export_GeneratesUniqueFilenameInsideExportDir_AndNeverUsesUserEnteredName()
        {
            var lib = new TemplateLibrary(CreateSubDir("hazardous_export"));
            var plan = new DevelopmentPlan();
            plan.AddAttributeStep(FakeGameWorld.AttrVigor);

            const string hazardousName = "../../evil:name?*<>|\"\\";
            var entry = new TemplateEntry
            {
                Kind = TemplateKind.Build,
                Name = hazardousName,
                SkillId = string.Empty,
                Plan = plan
            };

            var export1 = lib.ExportEntry(entry);
            var export2 = lib.ExportEntry(entry);

            Assert.True(export1.IsSuccess);
            Assert.True(export2.IsSuccess);
            Assert.NotEqual(export1.FilePath, export2.FilePath);

            string exportDirFull = Path.GetFullPath(lib.ExportDirectory);
            string path1Full = Path.GetFullPath(export1.FilePath);
            string path2Full = Path.GetFullPath(export2.FilePath);

            Assert.Equal(exportDirFull, Path.GetDirectoryName(path1Full));
            Assert.Equal(exportDirFull, Path.GetDirectoryName(path2Full));

            string file1 = Path.GetFileName(path1Full);
            string file2 = Path.GetFileName(path2Full);
            Assert.StartsWith("heroplanner_build_", file1, StringComparison.Ordinal);
            Assert.StartsWith("heroplanner_build_", file2, StringComparison.Ordinal);
            Assert.EndsWith(".json", file1, StringComparison.Ordinal);
            Assert.DoesNotContain("evil", file1, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("..", file1, StringComparison.Ordinal);

            // Hazardous display name is safely stored inside JSON payload, not in filesystem path
            var imported = lib.ImportFile(export1.FilePath, _catalog);
            Assert.True(imported.IsSuccess);
            Assert.Equal(hazardousName, imported.Entry.Name);
        }

        [Fact]
        public void Import_InvalidOrCorruptedFiles_AllRejectedAtomicallyWithConcreteErrorCodesAndZeroPartialImport()
        {
            var lib = new TemplateLibrary(CreateSubDir("reject_atomic"));
            var baselinePlan = new DevelopmentPlan();
            baselinePlan.AddFocusStep(FakeGameWorld.SkillOneHanded);
            var seedResult = lib.SaveTemplate(new TemplateEntry
            {
                Kind = TemplateKind.Build,
                Name = "Baseline Build",
                SkillId = string.Empty,
                Plan = baselinePlan
            }, _catalog);
            Assert.True(seedResult.IsSuccess);

            string baselineFileContent = File.ReadAllText(lib.LibraryFilePath, Encoding.UTF8);

            // Helper to write a candidate exchange file and assert atomic rejection
            void AssertRejected(
                string fileName,
                string jsonContent,
                TemplateOperationStatus expectedStatus,
                string expectedMessageCode)
            {
                string path = Path.Combine(lib.ImportDirectory, fileName);
                File.WriteAllText(path, jsonContent, new UTF8Encoding(false));

                var result = lib.ImportFile(path, _catalog);

                Assert.Equal(expectedStatus, result.Status);
                Assert.Equal(expectedMessageCode, result.MessageCode);
                Assert.Single(lib.GetEntries());
                Assert.Equal("Baseline Build", lib.GetEntries()[0].Name);
                Assert.Equal(baselineFileContent, File.ReadAllText(lib.LibraryFilePath, Encoding.UTF8));
            }

            // 1. Corrupted JSON file
            AssertRejected(
                "corrupt.json",
                "{broken json",
                TemplateOperationStatus.CorruptedFile,
                PlanMessageCodes.ErrImportCorrupted);

            // 2. Unknown version (version: 99)
            AssertRejected(
                "version99.json",
                "{\"version\":99,\"kind\":\"build\",\"name\":\"Future\",\"skillId\":\"\",\"plan\":{\"focusMode\":0,\"attributeMode\":0,\"focusSteps\":[\"OneHanded\"],\"attributeSteps\":[],\"perkIds\":[]}}",
                TemplateOperationStatus.UnsupportedVersion,
                PlanMessageCodes.ErrImportVersion);

            // 3. Unknown attribute ID
            AssertRejected(
                "unknown_attr.json",
                "{\"version\":1,\"kind\":\"build\",\"name\":\"BadAttr\",\"skillId\":\"\",\"plan\":{\"focusMode\":0,\"attributeMode\":0,\"focusSteps\":[],\"attributeSteps\":[\"NonExistentAttr\"],\"perkIds\":[]}}",
                TemplateOperationStatus.Invalid,
                PlanMessageCodes.ErrUnknownAttribute);

            // 4. Unknown skill ID
            AssertRejected(
                "unknown_skill.json",
                "{\"version\":1,\"kind\":\"build\",\"name\":\"BadSkill\",\"skillId\":\"\",\"plan\":{\"focusMode\":0,\"attributeMode\":0,\"focusSteps\":[\"FakeSkill\"],\"attributeSteps\":[],\"perkIds\":[]}}",
                TemplateOperationStatus.Invalid,
                PlanMessageCodes.ErrUnknownSkill);

            // 5. Unknown perk ID
            AssertRejected(
                "unknown_perk.json",
                "{\"version\":1,\"kind\":\"build\",\"name\":\"BadPerk\",\"skillId\":\"\",\"plan\":{\"focusMode\":0,\"attributeMode\":0,\"focusSteps\":[],\"attributeSteps\":[],\"perkIds\":[\"FakePerk999\"]}}",
                TemplateOperationStatus.Invalid,
                PlanMessageCodes.ErrUnknownPerk);

            // 6. Perk from wrong skill in branch
            AssertRejected(
                "wrong_skill_perk.json",
                "{\"version\":1,\"kind\":\"branch\",\"name\":\"WrongBranch\",\"skillId\":\"Bow\",\"plan\":{\"focusMode\":0,\"attributeMode\":0,\"focusSteps\":[],\"attributeSteps\":[],\"perkIds\":[\"OneHanded_25_A\"]}}",
                TemplateOperationStatus.Invalid,
                PlanMessageCodes.ErrPerkWrongSkill);

            // 7. Both alternative perks selected
            AssertRejected(
                "both_alts.json",
                "{\"version\":1,\"kind\":\"build\",\"name\":\"BothAlts\",\"skillId\":\"\",\"plan\":{\"focusMode\":0,\"attributeMode\":0,\"focusSteps\":[],\"attributeSteps\":[],\"perkIds\":[\"OneHanded_25_A\",\"OneHanded_25_B\"]}}",
                TemplateOperationStatus.Invalid,
                PlanMessageCodes.ErrBothAlternatives);

            // 8. Attribute target above game limit (base 1 + 10 steps = 11 > MaxAttribute 10)
            var tooManyAttrs = string.Join(",", Enumerable.Repeat("\"Vigor\"", 10));
            AssertRejected(
                "attr_limit.json",
                "{\"version\":1,\"kind\":\"build\",\"name\":\"OverAttr\",\"skillId\":\"\",\"plan\":{\"focusMode\":0,\"attributeMode\":0,\"focusSteps\":[],\"attributeSteps\":[" + tooManyAttrs + "],\"perkIds\":[]}}",
                TemplateOperationStatus.Invalid,
                PlanMessageCodes.ErrAttributeLimit);

            // 9. Focus target above game limit (6 steps > MaxFocusPerSkill 5)
            var tooManyFocus = string.Join(",", Enumerable.Repeat("\"OneHanded\"", 6));
            AssertRejected(
                "focus_limit.json",
                "{\"version\":1,\"kind\":\"build\",\"name\":\"OverFocus\",\"skillId\":\"\",\"plan\":{\"focusMode\":0,\"attributeMode\":0,\"focusSteps\":[" + tooManyFocus + "],\"attributeSteps\":[],\"perkIds\":[]}}",
                TemplateOperationStatus.Invalid,
                PlanMessageCodes.ErrFocusLimit);

            // 10. Branch with attribute or focus steps
            AssertRejected(
                "branch_spends.json",
                "{\"version\":1,\"kind\":\"branch\",\"name\":\"BranchSpends\",\"skillId\":\"Bow\",\"plan\":{\"focusMode\":0,\"attributeMode\":0,\"focusSteps\":[\"Bow\"],\"attributeSteps\":[],\"perkIds\":[\"Bow_25_A\"]}}",
                TemplateOperationStatus.Invalid,
                PlanMessageCodes.ErrBranchHasSpends);

            // 11. Branch with empty skillId
            AssertRejected(
                "branch_noskill.json",
                "{\"version\":1,\"kind\":\"branch\",\"name\":\"NoSkill\",\"skillId\":\"\",\"plan\":{\"focusMode\":0,\"attributeMode\":0,\"focusSteps\":[],\"attributeSteps\":[],\"perkIds\":[\"Bow_25_A\"]}}",
                TemplateOperationStatus.Invalid,
                PlanMessageCodes.ErrBranchSkillMissing);

            // 12. Build with non-empty skillId
            AssertRejected(
                "build_with_skill.json",
                "{\"version\":1,\"kind\":\"build\",\"name\":\"BuildSkill\",\"skillId\":\"Bow\",\"plan\":{\"focusMode\":0,\"attributeMode\":0,\"focusSteps\":[\"Bow\"],\"attributeSteps\":[],\"perkIds\":[]}}",
                TemplateOperationStatus.Invalid,
                PlanMessageCodes.ErrBuildHasSkillId);

            // 13. Invalid kind
            AssertRejected(
                "invalid_kind.json",
                "{\"version\":1,\"kind\":\"preset\",\"name\":\"BadKind\",\"skillId\":\"\",\"plan\":{\"focusMode\":0,\"attributeMode\":0,\"focusSteps\":[\"Bow\"],\"attributeSteps\":[],\"perkIds\":[]}}",
                TemplateOperationStatus.Invalid,
                PlanMessageCodes.ErrTemplateInvalidKind);
        }

        [Fact]
        public void NameConflicts_OnlyConflictWithinSameKindAndSkill_AndRespectAllowOverwrite()
        {
            var lib = new TemplateLibrary(CreateSubDir("name_conflicts"));

            var buildPlan1 = new DevelopmentPlan();
            buildPlan1.AddAttributeStep(FakeGameWorld.AttrVigor);

            var buildPlan2 = new DevelopmentPlan();
            buildPlan2.AddAttributeStep(FakeGameWorld.AttrIntelligence);

            var save1 = lib.SaveTemplate(new TemplateEntry
            {
                Kind = TemplateKind.Build,
                Name = "Vanguard",
                SkillId = string.Empty,
                Plan = buildPlan1
            }, _catalog);
            Assert.True(save1.IsSuccess);

            // Same kind + same name (case-insensitive) without allowOverwrite -> NameConflict, original preserved
            var conflict = lib.SaveTemplate(new TemplateEntry
            {
                Kind = TemplateKind.Build,
                Name = "vanguard",
                SkillId = string.Empty,
                Plan = buildPlan2
            }, _catalog, allowOverwrite: false);
            Assert.Equal(TemplateOperationStatus.NameConflict, conflict.Status);
            Assert.Equal(PlanMessageCodes.ErrTemplateNameConflict, conflict.MessageCode);
            Assert.Equal(2, lib.GetById(save1.Entry.Id).Plan.GetAttributeTarget(FakeGameWorld.AttrVigor));

            // Same name in different Kind (Branch vs Build) -> NO conflict
            var oneHandedBranchPlan = new DevelopmentPlan();
            oneHandedBranchPlan.PerkIds.Add(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25));
            var branch1 = lib.SaveTemplate(new TemplateEntry
            {
                Kind = TemplateKind.Branch,
                Name = "Vanguard",
                SkillId = FakeGameWorld.SkillOneHanded,
                Plan = oneHandedBranchPlan
            }, _catalog);
            Assert.True(branch1.IsSuccess);

            // Same name in different Branch skill (Bow vs OneHanded) -> NO conflict
            var bowBranchPlan = new DevelopmentPlan();
            bowBranchPlan.PerkIds.Add(FakeGameWorld.PerkA(FakeGameWorld.SkillBow, 25));
            var branch2 = lib.SaveTemplate(new TemplateEntry
            {
                Kind = TemplateKind.Branch,
                Name = "Vanguard",
                SkillId = FakeGameWorld.SkillBow,
                Plan = bowBranchPlan
            }, _catalog);
            Assert.True(branch2.IsSuccess);

            // Same name in same Branch skill -> NameConflict
            var bowBranchPlan2 = new DevelopmentPlan();
            bowBranchPlan2.PerkIds.Add(FakeGameWorld.PerkB(FakeGameWorld.SkillBow, 25));
            var branchConflict = lib.SaveTemplate(new TemplateEntry
            {
                Kind = TemplateKind.Branch,
                Name = "VANGUARD",
                SkillId = FakeGameWorld.SkillBow,
                Plan = bowBranchPlan2
            }, _catalog, allowOverwrite: false);
            Assert.Equal(TemplateOperationStatus.NameConflict, branchConflict.Status);

            // allowOverwrite: true replaces cleanly
            var overwrite = lib.SaveTemplate(new TemplateEntry
            {
                Kind = TemplateKind.Build,
                Name = "Vanguard",
                SkillId = string.Empty,
                Plan = buildPlan2
            }, _catalog, allowOverwrite: true);
            Assert.True(overwrite.IsSuccess);
            Assert.Single(lib.GetBuilds());
            Assert.Equal(2, lib.GetBuilds()[0].Plan.GetAttributeTarget(FakeGameWorld.AttrIntelligence));
            Assert.Equal(1, lib.GetBuilds()[0].Plan.GetAttributeTarget(FakeGameWorld.AttrVigor));
        }

        [Fact]
        public void EditingRenamingDuplicatingOrDeletingTemplate_NeverModifiesAssignedHeroPlanState()
        {
            var lib = new TemplateLibrary(CreateSubDir("template_isolation"));
            var originalPlan = new DevelopmentPlan();
            originalPlan.AddAttributeStep(FakeGameWorld.AttrVigor);
            originalPlan.AddFocusStep(FakeGameWorld.SkillOneHanded);
            originalPlan.PerkIds.Add(FakeGameWorld.PerkA(FakeGameWorld.SkillOneHanded, 25));

            var saved = lib.SaveTemplate(new TemplateEntry
            {
                Kind = TemplateKind.Build,
                Name = "Knight",
                SkillId = string.Empty,
                Plan = originalPlan
            }, _catalog);
            Assert.True(saved.IsSuccess);

            // Assign a copy of the template to a hero
            var heroState = new HeroPlanState
            {
                Revision = 1,
                Plan = lib.GetById(saved.Entry.Id).Plan.Clone()
            };
            var snapshotExpected = originalPlan.Clone();

            // 1. Edit template in library
            var editedEntry = lib.GetById(saved.Entry.Id);
            editedEntry.Plan.AddAttributeStep(FakeGameWorld.AttrSocial);
            editedEntry.Plan.PerkIds.Clear();
            editedEntry.Plan.PerkIds.Add(FakeGameWorld.PerkB(FakeGameWorld.SkillOneHanded, 25));
            Assert.True(lib.SaveTemplate(editedEntry, _catalog).IsSuccess);
            Assert.True(snapshotExpected.ContentEquals(heroState.Plan));

            // 2. Rename template
            Assert.True(lib.RenameTemplate(saved.Entry.Id, "Renamed Knight").IsSuccess);
            Assert.True(snapshotExpected.ContentEquals(heroState.Plan));

            // 3. Duplicate template
            var dup = lib.DuplicateTemplate(saved.Entry.Id, "Knight Copy");
            Assert.True(dup.IsSuccess);
            Assert.True(snapshotExpected.ContentEquals(heroState.Plan));

            // 4. Delete both templates
            Assert.True(lib.DeleteTemplate(saved.Entry.Id).IsSuccess);
            Assert.True(lib.DeleteTemplate(dup.Entry.Id).IsSuccess);
            Assert.Empty(lib.GetEntries());
            Assert.True(snapshotExpected.ContentEquals(heroState.Plan));
        }

        [Fact]
        public void AtomicWrite_WhenDiskErrorOccurs_PreservesValidLibraryJsonAndLeavesNoTempFiles()
        {
            var lib = new TemplateLibrary(CreateSubDir("atomic_write_error"));
            var firstPlan = new DevelopmentPlan();
            firstPlan.AddFocusStep(FakeGameWorld.SkillMedicine);

            var firstSave = lib.SaveTemplate(new TemplateEntry
            {
                Kind = TemplateKind.Build,
                Name = "Healer",
                SkillId = string.Empty,
                Plan = firstPlan
            }, _catalog);
            Assert.True(firstSave.IsSuccess);
            string validJsonBefore = File.ReadAllText(lib.LibraryFilePath, Encoding.UTF8);

            // Lock library.json exclusively so File.Replace fails with an IOException
            using (var lockStream = new FileStream(lib.LibraryFilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var secondPlan = new DevelopmentPlan();
                secondPlan.AddFocusStep(FakeGameWorld.SkillScouting);

                var failedSave = lib.SaveTemplate(new TemplateEntry
                {
                    Kind = TemplateKind.Build,
                    Name = "Scout",
                    SkillId = string.Empty,
                    Plan = secondPlan
                }, _catalog);

                Assert.Equal(TemplateOperationStatus.IoError, failedSave.Status);
                Assert.Equal(PlanMessageCodes.ErrIoFailure, failedSave.MessageCode);

                // In-memory state was NOT mutated on failed persist
                Assert.Single(lib.GetEntries());
                Assert.Equal("Healer", lib.GetEntries()[0].Name);
            }

            // No orphaned .tmp files left behind
            var tmpFiles = Directory.GetFiles(lib.RootDirectory, "*.tmp");
            Assert.Empty(tmpFiles);

            // Original library.json on disk is completely intact and loads cleanly
            Assert.Equal(validJsonBefore, File.ReadAllText(lib.LibraryFilePath, Encoding.UTF8));
            var reloaded = new TemplateLibrary(lib.RootDirectory);
            Assert.True(reloaded.Load().IsSuccess);
            Assert.Single(reloaded.GetEntries());
            Assert.Equal("Healer", reloaded.GetEntries()[0].Name);
        }
    }
}
