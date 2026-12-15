using OverhaulLib.Utils;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

namespace PlayerModelLib;

public enum TraitCombineMode
{
    Max,
    Min,
    Avg
}

public record ProvidedTrait(string Code, StatContribution? Stats = null);
public record StatContribution(IReadOnlyDictionary<string, double> Values, IReadOnlyDictionary<string, TraitCombineMode>? Blend = null);

public static class TraitStatsApplicator
{
    public const string StatKey = "trait";
    public delegate IEnumerable<ProvidedTrait> TraitProvider(EntityPlayer player);

    public static IDisposable RegisterProvider(string owner, TraitProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);

        lock (_lock)
        {
            var entry = new ProviderEntry(owner, provider);
            _providers = _providers
                .Where(existing => existing.Owner != owner)
                .Append(entry)
                .ToArray();
            return entry;
        }
    }

    private static void Remove(ProviderEntry entry)
    {
        lock (_lock)
        {
            _providers = _providers.Where(existing => !ReferenceEquals(existing, entry)).ToArray();
        }
    }

    internal static bool HasTrait(CharacterSystem characterSystem, EntityPlayer player, string requiredTrait)
    {
        if (string.IsNullOrEmpty(requiredTrait)) return false;

        foreach (string code in OtherPatches.gatherTraits(characterSystem, player))
        {
            if (CodesMatch(code, requiredTrait)) return true;
        }

        foreach (ProviderEntry entry in _providers)
        {
            try
            {
                foreach (ProvidedTrait trait in entry.Provider(player))
                {
                    if (CodesMatch(trait.Code, requiredTrait)) return true;
                }
            }
            catch (Exception exception)
            {
                Log.Error(player.Api, typeof(TraitStatsApplicator), $"Trait provider {entry.Owner} error: {exception}");
            }
        }

        return false;
    }

    private static bool CodesMatch(string code, string requiredTrait)
    {
        if (code == requiredTrait) return true;
        return StripGameDomain(code) == StripGameDomain(requiredTrait);
    }

    private static string StripGameDomain(string code)
    {
        const string gameDomain = "game:";
        return code.StartsWith(gameDomain) ? code.Substring(gameDomain.Length) : code;
    }

    internal static void Apply(CharacterSystem characterSystem, EntityPlayer player)
    {
        foreach ((_, EntityFloatStats stats) in player.Stats)
        {
            if (stats.ValuesByKey.ContainsKey(StatKey))
            {
                stats.Remove(StatKey);
            }
        }

        List<ProvidedTrait> candidates = [];
        HashSet<string> counter = [];

        void Collect(ProvidedTrait trait)
        {
            if (trait.Stats == null) return;
            if (!counter.Add(StripGameDomain(trait.Code))) return;
            candidates.Add(trait);
        }

        foreach (string code in OtherPatches.gatherTraits(characterSystem, player))
        {
            if (characterSystem.TraitsByCode.TryGetValue(code, out Trait? trait))
            {
                StatContribution? contribution = trait.Attributes is { Count: > 0 } ? new StatContribution(trait.Attributes) : null;
                Collect(new ProvidedTrait(code, contribution));
            }
        }
        foreach (ProviderEntry entry in _providers)
        {
            try
            {
                List<ProvidedTrait> provided = entry.Provider(player).ToList();
                foreach (ProvidedTrait trait in provided)
                {
                    Collect(trait);
                }
            }
            catch (Exception exception)
            {
                Log.Error(player.Api, typeof(TraitStatsApplicator), $"Trait provider '{entry.Owner}' error: {exception}");
            }
        }
        Dictionary<string, TraitCombineMode> effectiveModes = [];
        foreach (ProvidedTrait candidate in candidates)
        {
            IReadOnlyDictionary<string, TraitCombineMode>? statBlend = candidate.Stats!.Blend;
            if (statBlend == null) continue;

            foreach ((string stat, TraitCombineMode mode) in statBlend)
            {
                effectiveModes.TryAdd(stat, mode);
            }
        }

        Dictionary<string, double> totals = [];
        Dictionary<string, int> contributors = [];

        void Combine(string stat, double value)
        {
            TraitCombineMode? mode = effectiveModes.TryGetValue(stat, out TraitCombineMode declaredMode) ? declaredMode : null;
            if (mode == null)
            {
                totals[stat] = totals.TryGetValue(stat, out double sum) ? sum + value : value;
                return;
            }

            switch (mode.Value)
            {
                case TraitCombineMode.Max:
                    totals[stat] = totals.TryGetValue(stat, out double max) ? Math.Max(max, value) : value;
                    break;
                case TraitCombineMode.Min:
                    totals[stat] = totals.TryGetValue(stat, out double min) ? Math.Min(min, value) : value;
                    break;
                case TraitCombineMode.Avg:
                    totals[stat] = totals.TryGetValue(stat, out double avgSum) ? avgSum + value : value;
                    contributors[stat] = contributors.GetValueOrDefault(stat) + 1;
                    break;
            }
        }

        foreach (ProvidedTrait candidate in candidates)
        {
            foreach ((string stat, double value) in candidate.Stats!.Values)
            {
                Combine(stat, value);
            }
        }

        foreach ((string stat, double value) in totals)
        {
            double finalValue = value;
            if (effectiveModes.TryGetValue(stat, out var mode) && mode == TraitCombineMode.Avg)
            {
                finalValue = value / contributors[stat];
            }

            player.Stats.Set(stat, StatKey, (float)finalValue, true);
        }

        player.GetBehavior<EntityBehaviorHealth>()?.MarkDirty();
    }

    private sealed class ProviderEntry : IDisposable
    {
        public ProviderEntry(string owner, TraitProvider provider)
        {
            Owner = owner;
            Provider = provider;
        }

        public string Owner { get; }
        public TraitProvider Provider { get; }

        public void Dispose()
        {
            Remove(this);
        }
    }

    private static readonly object _lock = new();
    private static volatile ProviderEntry[] _providers = [];
}