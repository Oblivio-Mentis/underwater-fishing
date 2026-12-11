using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Raid
{
    public enum SkillId { None }

    public sealed class SkillBranch
    {
        public int Index { get; }
        public string Name { get; }
        public string ShortName { get; }
        public float Angle => Index * 45f;

        internal SkillBranch(int index, string name, string shortName)
        {
            Index = index;
            Name = name;
            ShortName = shortName;
        }
    }

    [Serializable]
    public sealed class ProgressionSection
    {
        public string key, title, parent;
    }

    [Serializable]
    public sealed class ProgressionGate
    {
        public string key;
        public int branch;
        public string[] requires;
    }

    [Serializable]
    public sealed class PerkDefinition
    {
        public string key, title, effect, line, unit, gate, item, upgrade, blocker;
        public int branch;
        public float baseValue;
        public bool team, provisional;
        public float[] values, secondary;
        public MaterialCost[] prices;
        public string[] requires, rankDescriptions;
        public SkillLine Line { get; internal set; }
        public int MaxRank => values.Length;
        public bool IsTechnology => !string.IsNullOrEmpty(item);
        public bool IsUnlock => IsTechnology && upgrade == "unlock";
        public IReadOnlyList<string> Inputs { get; internal set; }
    }

    public sealed class SkillNode
    {
        public PerkDefinition Definition { get; }
        public SkillId Id { get; }
        public SkillLine Line => Definition.Line;
        public int Rank { get; }
        public int Branch => Definition.branch;
        public int Stage => Rank;
        public bool Team => Definition.team;
        public bool Capstone => Definition.MaxRank == 1;
        public string LineName => Definition.title;
        public string Name => Definition.title;
        public string Effect => Definition.effect;
        public float Value => Definition.values[Rank - 1];
        public int Magnitude => Mathf.RoundToInt(Value);
        public string ValueText => SkillTreeDefinition.FormatValue(Line, Magnitude);
        public MaterialCost Cost => Definition.prices[Rank - 1];
        public string Key => FormattableString.Invariant($"{Definition.key}.{Rank:00}");
        internal IReadOnlyList<SkillId> Requirements { get; }

        internal SkillNode(PerkDefinition definition, int rank, SkillId id, SkillId[] requirements)
        {
            Definition = definition;
            Rank = rank;
            Id = id;
            Requirements = requirements;
        }
    }

    public static class SkillTreeDefinition
    {
        public const int BranchCount = 8, LinesPerBranch = 6, NodesPerBranch = 31;
        const int V6Base = 4096, IdStride = 16;
        static readonly string[] BranchKeys = {
            "harpoon", "suit", "fins", "ship", "logistics", "process", "feed", "gosha"
        };
        static readonly string[] Romans = { "", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X" };
        public static string Roman(int rank) => (uint)rank < Romans.Length ? Romans[rank] : "";

        [Serializable]
        sealed class Document
        {
            public string version;
            public int firstPurchaseBiomass, offlineGraceSeconds, chargeRefillBiomass;
            public ProgressionSection[] sections;
            public ProgressionGate[] gates;
            public PerkDefinition[] nodes;
        }

        sealed class Catalog
        {
            public Document Document;
            public Dictionary<SkillLine, PerkDefinition> Lines = new();
            public Dictionary<string, PerkDefinition> Keys = new();
            public Dictionary<SkillId, SkillNode> Purchases = new();
            public IReadOnlyList<SkillNode> Nodes;
            public IReadOnlyList<SkillBranch> Branches;
        }

        static Catalog cached;
        static Catalog Data => cached ??= Load();
        public static int StarterMinimum => Data.Document.firstPurchaseBiomass;
        public static int OfflineGrace => Data.Document.offlineGraceSeconds;
        public static int ChargePrice => Data.Document.chargeRefillBiomass;
        public static bool ActiveDevice(string kind) => TechCatalog.Find(kind)?.Upgrade("unlock")?.Perk is { } perk && string.IsNullOrEmpty(perk.blocker);
        public static IReadOnlyList<PerkDefinition> Perks => Data.Document.nodes;
        public static IReadOnlyList<ProgressionSection> Sections => Data.Document.sections;
        public static IReadOnlyList<ProgressionGate> Gates => Data.Document.gates;
        public static IReadOnlyList<SkillBranch> Branches => Data.Branches;
        public static IReadOnlyList<SkillNode> All => Data.Nodes;
        public static int MaxRank(SkillLine line) => Data.Lines.TryGetValue(line, out var node) ? node.MaxRank : 0;
        public static PerkDefinition Find(string key) => key != null && Data.Keys.TryGetValue(key, out var perk) ? perk : null;
        static SkillId WireId(SkillLine line, int rank) => (SkillId)(V6Base + (int)line * IdStride + rank);
        internal static bool IsRetiredMagnet(SkillId id) =>
            (int)id > (int)WireId(SkillLine.PersonalMagnet,0) && (int)id <= (int)WireId(SkillLine.PersonalMagnet,3);
        public static SkillId Id(SkillLine line, int rank) => rank > 0 && rank <= MaxRank(line) ? WireId(line, rank) : SkillId.None;
        public static SkillNode Get(SkillId id) => Data.Purchases.TryGetValue(id, out var node) ? node : null;
        public static IReadOnlyList<SkillId> Dependencies(SkillId id) => Get(id)?.Requirements ?? Array.Empty<SkillId>();

        public static bool IsAvailable(SkillId id, IReadOnlyCollection<SkillId> owned)
        {
            var node = Get(id);
            if (node == null || owned == null || !string.IsNullOrEmpty(node.Definition.blocker) || owned.Contains(id)) return false;
            foreach (var requirement in node.Requirements)
                if (!owned.Contains(requirement)) return false;
            return true;
        }

        public static int Rank(IReadOnlyList<SkillId> owned, SkillLine line)
        {
            if (owned == null || !Data.Lines.TryGetValue(line, out var definition) || !string.IsNullOrEmpty(definition.blocker)) return 0;
            int highest = 0, first = (int)WireId(line, 0);
            foreach (var id in owned)
            {
                int rank = (int)id - first;
                if (rank > highest && rank <= definition.MaxRank) highest = rank;
            }
            return highest;
        }

        public static float Amount(IReadOnlyList<SkillId> owned, SkillLine line)
        {
            if (!Data.Lines.TryGetValue(line, out var definition)) return 0;
            int rank = Rank(owned, line);
            return rank == 0 ? definition.baseValue : definition.values[rank - 1];
        }

        public static int Value(IReadOnlyList<SkillId> owned, SkillLine line) => Mathf.RoundToInt(Amount(owned, line));
        public static bool IsAbility(SkillLine line) => Data.Lines.TryGetValue(line, out var node) && node.unit == "ability";
        public static string FormatValue(SkillLine line, int value)
        {
            if (!Data.Lines.TryGetValue(line, out var node)) return "—";
            return node.unit switch
            {
                "metres" => $"+{value} м", "seconds" => $"{value} с",
                "secondsPerFish" => $"{value} с/рыба",
                "reduction" => $"−{value}%", "bonus" => $"+{value}%",
                "percent" => $"{value}%", "percentPerMinute" => $"{value}%/мин",
                "count" => $"{value}", _ => value.ToString()
            };
        }

        static Catalog Load()
        {
            var asset = Resources.Load<TextAsset>("ProgressionV6");
            var document = asset ? JsonUtility.FromJson<Document>(asset.text) : null;
            if (document?.version != "manual-coop-1" || document.sections == null || document.gates == null || document.nodes == null ||
                document.firstPurchaseBiomass <= 0 || document.offlineGraceSeconds <= 0 || document.chargeRefillBiomass <= 0)
                throw new InvalidOperationException("Invalid manual progression catalog.");

            var catalog = new Catalog { Document = document };
            var sections = document.sections.ToDictionary(section => section.key, StringComparer.Ordinal);
            var gates = document.gates.ToDictionary(gate => gate.key, StringComparer.Ordinal);
            var unique = new HashSet<string>(sections.Keys, StringComparer.Ordinal);
            foreach (var gate in document.gates)
                if (!unique.Add(gate.key)) throw new InvalidOperationException($"Duplicated gate {gate.key}.");
            foreach (var node in document.nodes)
            {
                if (!unique.Add(node.key) || !Enum.TryParse(node.line, out SkillLine line) || !Enum.IsDefined(typeof(SkillLine),line) ||
                    (node.values == null || node.values.Length != (string.IsNullOrEmpty(node.blocker) && node.unit != "ability" ? 3 : 1)) || node.prices == null || node.rankDescriptions == null ||
                    node.secondary == null || node.requires == null ||
                    node.MaxRank >= IdStride || node.prices.Length != node.MaxRank || node.rankDescriptions.Length != node.MaxRank ||
                    node.prices.Any(price => !price.IsValid || price.IsEmpty && string.IsNullOrEmpty(node.blocker)) ||
                    node.rankDescriptions.Any(string.IsNullOrWhiteSpace) || node.secondary.Any(value => !float.IsFinite(value)) ||
                    node.values.Any(value => !float.IsFinite(value) || string.IsNullOrEmpty(node.blocker) && value <= 0) ||
                    (node.secondary.Length != 0 && node.secondary.Length != node.MaxRank))
                    throw new InvalidOperationException($"Invalid progression definition {node.key}.");
                node.Line = line;
                node.Inputs = string.IsNullOrEmpty(node.gate) ? node.requires : gates[node.gate].requires;
                catalog.Lines.Add(line, node);
                catalog.Keys.Add(node.key, node);
            }

            var purchases = new List<SkillNode>();
            foreach (var node in document.nodes)
            {
                var prerequisites = new List<SkillId>();
                foreach (string key in node.Inputs)
                {
                    if (!catalog.Keys.TryGetValue(key, out var parent) || parent.branch != node.branch || parent.team != node.team ||
                        string.IsNullOrEmpty(node.blocker) && !string.IsNullOrEmpty(parent.blocker))
                        throw new InvalidOperationException($"Invalid prerequisite {key} for {node.key}.");
                    prerequisites.Add(WireId(parent.Line, 1));
                }
                for (int rank = 1; rank <= node.MaxRank; rank++)
                {
                    var id = WireId(node.Line, rank);
                    var required = rank == 1 ? prerequisites.ToArray() : new[] { WireId(node.Line, rank - 1) };
                    var purchase = new SkillNode(node, rank, id, required);
                    catalog.Purchases.Add(id, purchase);
                    purchases.Add(purchase);
                }
            }

            var available = new HashSet<SkillId>();
            while (true)
            {
                int count = available.Count;
                foreach (var node in purchases)
                    if (node.Requirements.All(available.Contains)) available.Add(node.Id);
                if (available.Count == purchases.Count) break;
                if (available.Count == count) throw new InvalidOperationException("Unreachable progression node.");
            }
            catalog.Nodes = purchases.AsReadOnly();
            catalog.Branches = BranchKeys.Select((key, index) => new SkillBranch(index, sections[key].title, sections[key].title)).ToArray();
            return catalog;
        }
    }
}
