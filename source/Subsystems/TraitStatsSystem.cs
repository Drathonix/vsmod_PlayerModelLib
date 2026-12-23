using HarmonyLib;
using OverhaulLib.Utils;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using static OpenTK.Graphics.OpenGL.GL;

namespace PlayerModelLib.source.Subsystems;

public enum TraitCombineMode
{
    // Default vanilla behavior
    Sum,
    Max,
    Min,
    Avg
}

public record ProvidedTrait(string Code, StatContribution? Stats = null);
public record StatContribution(IReadOnlyDictionary<string, double> Values, IReadOnlyDictionary<string, TraitCombineMode>? Blend = null);

public class TraitStatsSystem : ModSystem
{
    public static TraitStatsSystem INSTANCE;
    public const string StatKey = "trait";

    public delegate void ProvideTraitsHandler(CharacterSystem characterSystem, EntityPlayer player, Action<ProvidedTrait> traitAcceptor);
    public event ProvideTraitsHandler? ProvideTraitsEvent;
    public TraitStatsSystem()
    {
        INSTANCE = this;
    }

    public override void Start(ICoreAPI api)
    {
        ProvideTraitsEvent += Event_ProvideTraits;
    }

    internal void Event_ProvideTraits(CharacterSystem characterSystem, EntityPlayer player, Action<ProvidedTrait> traitAcceptor) {
        foreach (string code in OtherPatches.gatherTraits(characterSystem, player))
        {
            if (characterSystem.TraitsByCode.TryGetValue(code, out Trait? trait))
            {
                StatContribution? contribution = trait.Attributes.Count > 0 ? new StatContribution(trait.Attributes) : null;
                traitAcceptor(new ProvidedTrait(code, contribution));
            }
        }
    }
    

    public override void Dispose()
    {
        ProvideTraitsEvent -= Event_ProvideTraits;
    }

    internal bool HasTrait(CharacterSystem characterSystem, EntityPlayer player, string? requiredTrait)
    {
        if (string.IsNullOrEmpty(requiredTrait)) return false;

        foreach (ProvideTraitsHandler provider in ProvideTraitsEvent?.GetInvocationList() ?? [])
        {
            bool found = false;
            try
            {
                provider.Invoke(characterSystem, player, trait =>
                {
                    if (trait.Code == requiredTrait)
                    {
                        found = true;
                    }
                });
            }
            catch (Exception e)
            {
                Log.Error(player.Api, typeof(TraitStatsSystem), "Trait provider threw an exception");
                player.Api.Logger.LogException(EnumLogType.Error, e);
            }
            if (found)
            {
                return true;
            }
        }
        return false;
    }

    private static string StripGameDomain(string code)
    {
        const string gameDomain = "game:";
        return code.StartsWith(gameDomain) ? code.Substring(gameDomain.Length) : code;
    }

    internal void Apply(CharacterSystem characterSystem, EntityPlayer player)
    {
        // Remove all stat modifiers of type "trait"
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

        foreach (ProvideTraitsHandler provider in ProvideTraitsEvent?.GetInvocationList() ?? [])
        {
            try
            {
                provider.Invoke(characterSystem,player, Collect);
            } catch(Exception e)
            {
                Log.Error(player.Api, typeof(TraitStatsSystem), "Trait provider threw an exception");
                player.Api.Logger.LogException(EnumLogType.Error,e);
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
            TraitCombineMode mode = effectiveModes.Get(stat,TraitCombineMode.Sum);

            switch (mode)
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
                default:
                    totals[stat] = totals.TryGetValue(stat, out double sum) ? sum + value : value;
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
}