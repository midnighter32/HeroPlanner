using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using HeroPlanner.Core.Calculation;
using HeroPlanner.Core.Models;
using HeroPlanner.Core.Serialization;

namespace HeroPlanner.Core.Library
{
    public enum TemplateKind
    {
        Build = 0,
        Branch = 1
    }

    public sealed class TemplateEntry
    {
        public string Id { get; set; } = string.Empty;

        public TemplateKind Kind { get; set; } = TemplateKind.Build;

        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Always empty string for Build templates; required skill StringId for Branch templates.
        /// </summary>
        public string SkillId { get; set; } = string.Empty;

        public DevelopmentPlan Plan { get; set; } = new DevelopmentPlan();

        public TemplateEntry Clone()
        {
            return new TemplateEntry
            {
                Id = Id ?? string.Empty,
                Kind = Kind,
                Name = Name ?? string.Empty,
                SkillId = SkillId ?? string.Empty,
                Plan = Plan?.Clone() ?? new DevelopmentPlan()
            };
        }
    }

    public enum TemplateOperationStatus
    {
        Ok = 0,
        NameConflict = 1,
        NotFound = 2,
        Invalid = 3,
        UnsupportedVersion = 4,
        CorruptedFile = 5,
        IoError = 6
    }

    public sealed class TemplateOperationResult
    {
        public TemplateOperationResult(
            TemplateOperationStatus status,
            TemplateEntry entry = null,
            string filePath = null,
            string messageCode = null,
            IReadOnlyDictionary<string, string> messageArgs = null,
            IReadOnlyList<ValidationError> validationErrors = null)
        {
            Status = status;
            Entry = entry;
            FilePath = filePath;
            MessageCode = messageCode;
            MessageArgs = messageArgs ?? new Dictionary<string, string>(StringComparer.Ordinal);
            ValidationErrors = validationErrors ?? Array.Empty<ValidationError>();
        }

        public TemplateOperationStatus Status { get; }

        public bool IsSuccess => Status == TemplateOperationStatus.Ok;

        public TemplateEntry Entry { get; }

        public string FilePath { get; }

        public string MessageCode { get; }

        public IReadOnlyDictionary<string, string> MessageArgs { get; }

        public IReadOnlyList<ValidationError> ValidationErrors { get; }
    }

    /// <summary>
    /// Personal template library stored under Documents\Mount and Blade II Bannerlord\Configs\HeroPlanner.
    /// Stores portable full builds and single-skill branches with strict JSON schema and atomic file replacement.
    /// </summary>
    public sealed class TemplateLibrary
    {
        public const string KindBuild = "build";
        public const string KindBranch = "branch";

        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        private readonly object _sync = new object();
        private List<TemplateEntry> _entries = new List<TemplateEntry>();
        private bool _loaded;

        public TemplateLibrary()
            : this(GetDefaultRootDirectory())
        {
        }

        public TemplateLibrary(string rootDirectory)
        {
            if (string.IsNullOrWhiteSpace(rootDirectory))
            {
                throw new ArgumentException("Root directory cannot be null or empty.", nameof(rootDirectory));
            }

            RootDirectory = rootDirectory;
            LibraryFilePath = Path.Combine(rootDirectory, "library.json");
            ImportDirectory = Path.Combine(rootDirectory, "Import");
            ExportDirectory = Path.Combine(rootDirectory, "Export");
        }

        public string RootDirectory { get; }

        public string LibraryFilePath { get; }

        public string ImportDirectory { get; }

        public string ExportDirectory { get; }

        public static string GetDefaultRootDirectory()
        {
            string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            return Path.Combine(documents, "Mount and Blade II Bannerlord", "Configs", "HeroPlanner");
        }

        public void EnsureDirectories()
        {
            Directory.CreateDirectory(RootDirectory);
            Directory.CreateDirectory(ImportDirectory);
            Directory.CreateDirectory(ExportDirectory);
        }

        public TemplateOperationResult Load()
        {
            lock (_sync)
            {
                return LoadUnsafe();
            }
        }

        public IReadOnlyList<TemplateEntry> GetEntries()
        {
            lock (_sync)
            {
                EnsureLoadedIfPossibleUnsafe();
                return _entries.Select(e => e.Clone()).ToArray();
            }
        }

        public IReadOnlyList<TemplateEntry> GetBuilds()
        {
            lock (_sync)
            {
                EnsureLoadedIfPossibleUnsafe();
                return _entries
                    .Where(e => e.Kind == TemplateKind.Build)
                    .Select(e => e.Clone())
                    .ToArray();
            }
        }

        public IReadOnlyList<TemplateEntry> GetBranches(string skillId = null)
        {
            lock (_sync)
            {
                EnsureLoadedIfPossibleUnsafe();
                return _entries
                    .Where(e => e.Kind == TemplateKind.Branch &&
                                (string.IsNullOrEmpty(skillId) ||
                                 string.Equals(e.SkillId, skillId, StringComparison.Ordinal)))
                    .Select(e => e.Clone())
                    .ToArray();
            }
        }

        public TemplateEntry GetById(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            lock (_sync)
            {
                EnsureLoadedIfPossibleUnsafe();
                var found = _entries.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.Ordinal));
                return found?.Clone();
            }
        }

        public TemplateOperationResult SaveTemplate(TemplateEntry entry, bool allowOverwrite = false)
        {
            return SaveTemplate(entry, catalog: null, allowOverwrite: allowOverwrite);
        }

        public TemplateOperationResult SaveTemplate(
            TemplateEntry entry,
            GameCatalog catalog,
            bool allowOverwrite = false)
        {
            if (entry == null)
            {
                return new TemplateOperationResult(
                    TemplateOperationStatus.Invalid,
                    messageCode: PlanMessageCodes.ErrPlanNull);
            }

            lock (_sync)
            {
                var loadCheck = EnsureLoadedUnsafe();
                if (!loadCheck.IsSuccess)
                {
                    return loadCheck;
                }

                var normalized = NormalizeAndValidateEntry(entry, catalog, out var validationFailure);
                if (validationFailure != null)
                {
                    return validationFailure;
                }

                var candidateList = _entries.Select(e => e.Clone()).ToList();

                int existingByIdIndex = !string.IsNullOrEmpty(normalized.Id)
                    ? candidateList.FindIndex(e => string.Equals(e.Id, normalized.Id, StringComparison.Ordinal))
                    : -1;

                int conflictIndex = candidateList.FindIndex(e =>
                    e.Kind == normalized.Kind &&
                    string.Equals(e.SkillId, normalized.SkillId, StringComparison.Ordinal) &&
                    string.Equals(e.Name, normalized.Name, StringComparison.OrdinalIgnoreCase) &&
                    (existingByIdIndex < 0 || !string.Equals(e.Id, normalized.Id, StringComparison.Ordinal)));

                if (conflictIndex >= 0)
                {
                    if (!allowOverwrite)
                    {
                        return new TemplateOperationResult(
                            TemplateOperationStatus.NameConflict,
                            messageCode: PlanMessageCodes.ErrTemplateNameConflict,
                            messageArgs: new Dictionary<string, string>(StringComparer.Ordinal)
                            {
                                ["NAME"] = normalized.Name
                            });
                    }

                    if (existingByIdIndex >= 0 && existingByIdIndex != conflictIndex)
                    {
                        // Replacing another entry with the same name while updating existingByIdIndex
                        candidateList[existingByIdIndex] = normalized;
                        candidateList.RemoveAt(conflictIndex);
                    }
                    else
                    {
                        // Overwrite in place, keeping the existing entry's ID if caller did not supply one
                        if (string.IsNullOrEmpty(normalized.Id))
                        {
                            normalized.Id = candidateList[conflictIndex].Id;
                        }

                        candidateList[conflictIndex] = normalized;
                    }
                }
                else
                {
                    if (string.IsNullOrEmpty(normalized.Id))
                    {
                        normalized.Id = Guid.NewGuid().ToString("N");
                    }

                    if (existingByIdIndex >= 0)
                    {
                        candidateList[existingByIdIndex] = normalized;
                    }
                    else
                    {
                        candidateList.Add(normalized);
                    }
                }

                var persistResult = PersistEntriesUnsafe(candidateList);
                if (!persistResult.IsSuccess)
                {
                    return persistResult;
                }

                _entries = candidateList;
                return new TemplateOperationResult(TemplateOperationStatus.Ok, entry: normalized.Clone());
            }
        }

        public TemplateOperationResult DuplicateTemplate(string id, string newName, bool allowOverwrite = false)
        {
            if (string.IsNullOrEmpty(id))
            {
                return new TemplateOperationResult(
                    TemplateOperationStatus.NotFound,
                    messageCode: PlanMessageCodes.ErrTemplateNotFound);
            }

            string trimmedName = (newName ?? string.Empty).Trim();
            if (trimmedName.Length == 0)
            {
                return new TemplateOperationResult(
                    TemplateOperationStatus.Invalid,
                    messageCode: PlanMessageCodes.ErrTemplateNameEmpty);
            }

            lock (_sync)
            {
                var loadCheck = EnsureLoadedUnsafe();
                if (!loadCheck.IsSuccess)
                {
                    return loadCheck;
                }

                var source = _entries.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.Ordinal));
                if (source == null)
                {
                    return new TemplateOperationResult(
                        TemplateOperationStatus.NotFound,
                        messageCode: PlanMessageCodes.ErrTemplateNotFound);
                }

                var copy = source.Clone();
                copy.Id = Guid.NewGuid().ToString("N");
                copy.Name = trimmedName;

                return SaveTemplate(copy, catalog: null, allowOverwrite: allowOverwrite);
            }
        }

        public TemplateOperationResult RenameTemplate(string id, string newName, bool allowOverwrite = false)
        {
            if (string.IsNullOrEmpty(id))
            {
                return new TemplateOperationResult(
                    TemplateOperationStatus.NotFound,
                    messageCode: PlanMessageCodes.ErrTemplateNotFound);
            }

            string trimmedName = (newName ?? string.Empty).Trim();
            if (trimmedName.Length == 0)
            {
                return new TemplateOperationResult(
                    TemplateOperationStatus.Invalid,
                    messageCode: PlanMessageCodes.ErrTemplateNameEmpty);
            }

            lock (_sync)
            {
                var loadCheck = EnsureLoadedUnsafe();
                if (!loadCheck.IsSuccess)
                {
                    return loadCheck;
                }

                var candidateList = _entries.Select(e => e.Clone()).ToList();
                int targetIndex = candidateList.FindIndex(e => string.Equals(e.Id, id, StringComparison.Ordinal));
                if (targetIndex < 0)
                {
                    return new TemplateOperationResult(
                        TemplateOperationStatus.NotFound,
                        messageCode: PlanMessageCodes.ErrTemplateNotFound);
                }

                var target = candidateList[targetIndex];
                int conflictIndex = candidateList.FindIndex(e =>
                    !string.Equals(e.Id, target.Id, StringComparison.Ordinal) &&
                    e.Kind == target.Kind &&
                    string.Equals(e.SkillId, target.SkillId, StringComparison.Ordinal) &&
                    string.Equals(e.Name, trimmedName, StringComparison.OrdinalIgnoreCase));

                if (conflictIndex >= 0)
                {
                    if (!allowOverwrite)
                    {
                        return new TemplateOperationResult(
                            TemplateOperationStatus.NameConflict,
                            messageCode: PlanMessageCodes.ErrTemplateNameConflict,
                            messageArgs: new Dictionary<string, string>(StringComparer.Ordinal)
                            {
                                ["NAME"] = trimmedName
                            });
                    }

                    target.Name = trimmedName;
                    candidateList.RemoveAt(conflictIndex);
                }
                else
                {
                    target.Name = trimmedName;
                }

                var persistResult = PersistEntriesUnsafe(candidateList);
                if (!persistResult.IsSuccess)
                {
                    return persistResult;
                }

                _entries = candidateList;
                return new TemplateOperationResult(TemplateOperationStatus.Ok, entry: target.Clone());
            }
        }

        public TemplateOperationResult DeleteTemplate(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return new TemplateOperationResult(
                    TemplateOperationStatus.NotFound,
                    messageCode: PlanMessageCodes.ErrTemplateNotFound);
            }

            lock (_sync)
            {
                var loadCheck = EnsureLoadedUnsafe();
                if (!loadCheck.IsSuccess)
                {
                    return loadCheck;
                }

                var candidateList = _entries.Select(e => e.Clone()).ToList();
                int index = candidateList.FindIndex(e => string.Equals(e.Id, id, StringComparison.Ordinal));
                if (index < 0)
                {
                    return new TemplateOperationResult(
                        TemplateOperationStatus.NotFound,
                        messageCode: PlanMessageCodes.ErrTemplateNotFound);
                }

                var removed = candidateList[index];
                candidateList.RemoveAt(index);

                var persistResult = PersistEntriesUnsafe(candidateList);
                if (!persistResult.IsSuccess)
                {
                    return persistResult;
                }

                _entries = candidateList;
                return new TemplateOperationResult(TemplateOperationStatus.Ok, entry: removed.Clone());
            }
        }

        public IReadOnlyList<string> ListExportFiles()
        {
            return ListJsonFilesInDirectory(ExportDirectory);
        }

        public IReadOnlyList<string> ListImportFiles()
        {
            return ListJsonFilesInDirectory(ImportDirectory);
        }

        /// <summary>
        /// Exports a single template entry into ExportDirectory using a generated unique filename
        /// (never derives file paths from user-entered template names).
        /// </summary>
        public TemplateOperationResult ExportEntry(TemplateEntry entry)
        {
            if (entry == null)
            {
                return new TemplateOperationResult(
                    TemplateOperationStatus.Invalid,
                    messageCode: PlanMessageCodes.ErrPlanNull);
            }

            var normalized = NormalizeAndValidateEntry(entry, catalog: null, out var failure);
            if (failure != null)
            {
                return failure;
            }

            var dto = new TemplateExchangeDto
            {
                Version = HeroPlanJson.CurrentSchemaVersion,
                Kind = ToKindString(normalized.Kind),
                Name = normalized.Name,
                SkillId = normalized.Kind == TemplateKind.Branch ? normalized.SkillId : string.Empty,
                Plan = HeroPlanJson.ToDto(normalized.Plan)
            };

            string json = HeroPlanJson.SerializeTemplateExchange(dto);
            string kindTag = normalized.Kind == TemplateKind.Branch ? KindBranch : KindBuild;
            string timestamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string shortGuid = Guid.NewGuid().ToString("N").Substring(0, 8);
            string fileName = $"heroplanner_{kindTag}_{timestamp}_{shortGuid}.json";

            try
            {
                EnsureDirectories();
                string fullPath = Path.Combine(ExportDirectory, fileName);
                WriteFileAtomic(fullPath, json);
                return new TemplateOperationResult(
                    TemplateOperationStatus.Ok,
                    entry: normalized.Clone(),
                    filePath: fullPath);
            }
            catch (Exception)
            {
                return new TemplateOperationResult(
                    TemplateOperationStatus.IoError,
                    messageCode: PlanMessageCodes.ErrIoFailure);
            }
        }

        public TemplateOperationResult ExportEntryById(string id)
        {
            var entry = GetById(id);
            if (entry == null)
            {
                return new TemplateOperationResult(
                    TemplateOperationStatus.NotFound,
                    messageCode: PlanMessageCodes.ErrTemplateNotFound);
            }

            return ExportEntry(entry);
        }

        /// <summary>
        /// Imports a single template exchange JSON file into the library with strict validation.
        /// Any error rejects the import atomically without mutating library.json or in-memory entries.
        /// </summary>
        public TemplateOperationResult ImportFile(string filePath, GameCatalog catalog, bool allowOverwrite = false)
        {
            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                return new TemplateOperationResult(
                    TemplateOperationStatus.NotFound,
                    messageCode: PlanMessageCodes.ErrTemplateNotFound);
            }

            string json;
            try
            {
                json = File.ReadAllText(filePath, Utf8NoBom);
            }
            catch (Exception)
            {
                return new TemplateOperationResult(
                    TemplateOperationStatus.IoError,
                    messageCode: PlanMessageCodes.ErrIoFailure);
            }

            if (!HeroPlanJson.TryDeserializeTemplateExchange(json, out var dto))
            {
                return new TemplateOperationResult(
                    TemplateOperationStatus.CorruptedFile,
                    messageCode: PlanMessageCodes.ErrImportCorrupted);
            }

            if (dto.Version != HeroPlanJson.CurrentSchemaVersion)
            {
                return new TemplateOperationResult(
                    TemplateOperationStatus.UnsupportedVersion,
                    messageCode: PlanMessageCodes.ErrImportVersion,
                    messageArgs: new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["VERSION"] = dto.Version.ToString(CultureInfo.InvariantCulture)
                    });
            }

            if (!TryParseKind(dto.Kind, out var kind))
            {
                return new TemplateOperationResult(
                    TemplateOperationStatus.Invalid,
                    messageCode: PlanMessageCodes.ErrTemplateInvalidKind,
                    messageArgs: new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["KIND"] = dto.Kind ?? string.Empty
                    });
            }

            string trimmedName = (dto.Name ?? string.Empty).Trim();
            if (trimmedName.Length == 0)
            {
                return new TemplateOperationResult(
                    TemplateOperationStatus.Invalid,
                    messageCode: PlanMessageCodes.ErrTemplateNameEmpty);
            }

            if (!HeroPlanJson.TryFromDto(dto.Plan, out var plan, out string dtoErr))
            {
                return new TemplateOperationResult(
                    TemplateOperationStatus.Invalid,
                    messageCode: dtoErr ?? PlanMessageCodes.ErrPlanNull);
            }

            string rawSkillId = dto.SkillId ?? string.Empty;
            if (kind == TemplateKind.Build && rawSkillId.Length > 0)
            {
                return new TemplateOperationResult(
                    TemplateOperationStatus.Invalid,
                    messageCode: PlanMessageCodes.ErrBuildHasSkillId);
            }

            var entry = new TemplateEntry
            {
                Id = Guid.NewGuid().ToString("N"),
                Kind = kind,
                Name = trimmedName,
                SkillId = kind == TemplateKind.Branch ? rawSkillId : string.Empty,
                Plan = plan
            };

            return SaveTemplate(entry, catalog, allowOverwrite);
        }

        private TemplateOperationResult EnsureLoadedUnsafe()
        {
            if (_loaded)
            {
                return new TemplateOperationResult(TemplateOperationStatus.Ok);
            }

            return LoadUnsafe();
        }

        private void EnsureLoadedIfPossibleUnsafe()
        {
            if (!_loaded)
            {
                LoadUnsafe();
            }
        }

        private TemplateOperationResult LoadUnsafe()
        {
            if (!File.Exists(LibraryFilePath))
            {
                _entries = new List<TemplateEntry>();
                _loaded = true;
                return new TemplateOperationResult(TemplateOperationStatus.Ok);
            }

            string json;
            try
            {
                json = File.ReadAllText(LibraryFilePath, Utf8NoBom);
            }
            catch (Exception)
            {
                return new TemplateOperationResult(
                    TemplateOperationStatus.IoError,
                    messageCode: PlanMessageCodes.ErrIoFailure);
            }

            if (!HeroPlanJson.TryDeserializeLibraryFile(json, out var fileDto))
            {
                return new TemplateOperationResult(
                    TemplateOperationStatus.CorruptedFile,
                    messageCode: PlanMessageCodes.ErrLibraryCorrupted);
            }

            if (fileDto.Version != HeroPlanJson.CurrentSchemaVersion)
            {
                return new TemplateOperationResult(
                    TemplateOperationStatus.UnsupportedVersion,
                    messageCode: PlanMessageCodes.ErrLibraryVersion,
                    messageArgs: new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["VERSION"] = fileDto.Version.ToString(CultureInfo.InvariantCulture)
                    });
            }

            var loadedEntries = new List<TemplateEntry>();
            if (fileDto.Entries != null)
            {
                for (int i = 0; i < fileDto.Entries.Count; i++)
                {
                    var item = fileDto.Entries[i];
                    if (item == null ||
                        (item.Version != 0 && item.Version != HeroPlanJson.CurrentSchemaVersion) ||
                        !TryParseKind(item.Kind, out var kind) ||
                        !HeroPlanJson.TryFromDto(item.Plan, out var plan, out _))
                    {
                        return new TemplateOperationResult(
                            TemplateOperationStatus.CorruptedFile,
                            messageCode: PlanMessageCodes.ErrLibraryCorrupted);
                    }

                    string name = (item.Name ?? string.Empty).Trim();
                    if (name.Length == 0)
                    {
                        return new TemplateOperationResult(
                            TemplateOperationStatus.CorruptedFile,
                            messageCode: PlanMessageCodes.ErrLibraryCorrupted);
                    }

                    string skillId = kind == TemplateKind.Branch ? (item.SkillId ?? string.Empty) : string.Empty;
                    if (kind == TemplateKind.Branch && skillId.Length == 0)
                    {
                        return new TemplateOperationResult(
                            TemplateOperationStatus.CorruptedFile,
                            messageCode: PlanMessageCodes.ErrLibraryCorrupted);
                    }

                    loadedEntries.Add(new TemplateEntry
                    {
                        Id = string.IsNullOrEmpty(item.Id) ? Guid.NewGuid().ToString("N") : item.Id,
                        Kind = kind,
                        Name = name,
                        SkillId = skillId,
                        Plan = plan
                    });
                }
            }

            _entries = loadedEntries;
            _loaded = true;
            return new TemplateOperationResult(TemplateOperationStatus.Ok);
        }

        private TemplateOperationResult PersistEntriesUnsafe(List<TemplateEntry> entries)
        {
            var dto = new TemplateLibraryFileDto
            {
                Version = HeroPlanJson.CurrentSchemaVersion,
                Entries = entries.Select(e => new LibraryEntryDto
                {
                    Id = e.Id,
                    Version = HeroPlanJson.CurrentSchemaVersion,
                    Kind = ToKindString(e.Kind),
                    Name = e.Name,
                    SkillId = e.Kind == TemplateKind.Branch ? e.SkillId : string.Empty,
                    Plan = HeroPlanJson.ToDto(e.Plan)
                }).ToList()
            };

            string json = HeroPlanJson.SerializeLibraryFile(dto);

            try
            {
                EnsureDirectories();
                WriteFileAtomic(LibraryFilePath, json);
                return new TemplateOperationResult(TemplateOperationStatus.Ok);
            }
            catch (Exception)
            {
                return new TemplateOperationResult(
                    TemplateOperationStatus.IoError,
                    messageCode: PlanMessageCodes.ErrIoFailure);
            }
        }

        private static TemplateEntry NormalizeAndValidateEntry(
            TemplateEntry source,
            GameCatalog catalog,
            out TemplateOperationResult failure)
        {
            failure = null;

            string trimmedName = (source.Name ?? string.Empty).Trim();
            if (trimmedName.Length == 0)
            {
                failure = new TemplateOperationResult(
                    TemplateOperationStatus.Invalid,
                    messageCode: PlanMessageCodes.ErrTemplateNameEmpty);
                return null;
            }

            if (source.Plan == null)
            {
                failure = new TemplateOperationResult(
                    TemplateOperationStatus.Invalid,
                    messageCode: PlanMessageCodes.ErrPlanNull);
                return null;
            }

            if (!Enum.IsDefined(typeof(TemplateKind), source.Kind))
            {
                failure = new TemplateOperationResult(
                    TemplateOperationStatus.Invalid,
                    messageCode: PlanMessageCodes.ErrTemplateInvalidKind);
                return null;
            }

            if (!Enum.IsDefined(typeof(SpendMode), source.Plan.FocusMode) ||
                !Enum.IsDefined(typeof(SpendMode), source.Plan.AttributeMode))
            {
                failure = new TemplateOperationResult(
                    TemplateOperationStatus.Invalid,
                    messageCode: PlanMessageCodes.ErrInvalidSpendMode);
                return null;
            }

            var planClone = source.Plan.Clone();
            string skillId = source.Kind == TemplateKind.Branch ? (source.SkillId ?? string.Empty) : string.Empty;

            if (source.Kind == TemplateKind.Build)
            {
                if (!string.IsNullOrEmpty(source.SkillId))
                {
                    failure = new TemplateOperationResult(
                        TemplateOperationStatus.Invalid,
                        messageCode: PlanMessageCodes.ErrBuildHasSkillId);
                    return null;
                }

                if (planClone.IsEmpty)
                {
                    failure = new TemplateOperationResult(
                        TemplateOperationStatus.Invalid,
                        messageCode: PlanMessageCodes.ErrPlanEmpty);
                    return null;
                }

                if (catalog != null)
                {
                    var validation = PlanValidator.ValidatePlan(planClone, catalog, allowEmpty: false);
                    if (!validation.IsValid)
                    {
                        failure = new TemplateOperationResult(
                            TemplateOperationStatus.Invalid,
                            messageCode: validation.FirstError.MessageCode,
                            messageArgs: validation.FirstError.Arguments,
                            validationErrors: validation.Errors);
                        return null;
                    }
                }
            }
            else
            {
                if (string.IsNullOrEmpty(skillId))
                {
                    failure = new TemplateOperationResult(
                        TemplateOperationStatus.Invalid,
                        messageCode: PlanMessageCodes.ErrBranchSkillMissing);
                    return null;
                }

                if (planClone.AttributeSteps.Count > 0 || planClone.FocusSteps.Count > 0)
                {
                    failure = new TemplateOperationResult(
                        TemplateOperationStatus.Invalid,
                        messageCode: PlanMessageCodes.ErrBranchHasSpends);
                    return null;
                }

                if (planClone.PerkIds.Count == 0)
                {
                    failure = new TemplateOperationResult(
                        TemplateOperationStatus.Invalid,
                        messageCode: PlanMessageCodes.ErrPlanEmpty);
                    return null;
                }

                if (catalog != null)
                {
                    var validation = PlanValidator.ValidateBranch(skillId, planClone, catalog, allowEmpty: false);
                    if (!validation.IsValid)
                    {
                        failure = new TemplateOperationResult(
                            TemplateOperationStatus.Invalid,
                            messageCode: validation.FirstError.MessageCode,
                            messageArgs: validation.FirstError.Arguments,
                            validationErrors: validation.Errors);
                        return null;
                    }
                }
            }

            return new TemplateEntry
            {
                Id = source.Id ?? string.Empty,
                Kind = source.Kind,
                Name = trimmedName,
                SkillId = skillId,
                Plan = planClone
            };
        }

        private static IReadOnlyList<string> ListJsonFilesInDirectory(string directory)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
                {
                    return Array.Empty<string>();
                }

                return Directory.GetFiles(directory, "*.json", SearchOption.TopDirectoryOnly)
                    .OrderByDescending(f => File.GetLastWriteTimeUtc(f))
                    .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .ToArray();
            }
            catch (Exception)
            {
                return Array.Empty<string>();
            }
        }

        private static void WriteFileAtomic(string destinationPath, string content)
        {
            string directory = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string tempPath = destinationPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var fs = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(fs, Utf8NoBom))
                {
                    writer.Write(content);
                    writer.Flush();
                    fs.Flush(flushToDisk: true);
                }

                if (File.Exists(destinationPath))
                {
                    File.Replace(tempPath, destinationPath, destinationBackupFileName: null, ignoreMetadataErrors: true);
                }
                else
                {
                    File.Move(tempPath, destinationPath);
                }
            }
            catch
            {
                try
                {
                    if (File.Exists(tempPath))
                    {
                        File.Delete(tempPath);
                    }
                }
                catch
                {
                    // Best-effort temp cleanup.
                }

                throw;
            }
        }

        private static string ToKindString(TemplateKind kind)
        {
            return kind == TemplateKind.Branch ? KindBranch : KindBuild;
        }

        private static bool TryParseKind(string value, out TemplateKind kind)
        {
            if (string.Equals(value, KindBuild, StringComparison.Ordinal))
            {
                kind = TemplateKind.Build;
                return true;
            }

            if (string.Equals(value, KindBranch, StringComparison.Ordinal))
            {
                kind = TemplateKind.Branch;
                return true;
            }

            kind = TemplateKind.Build;
            return false;
        }
    }
}
