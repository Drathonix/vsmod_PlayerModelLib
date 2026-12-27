using HarmonyLib;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Util;

namespace PlayerModelLib;

/// <summary>
/// Fixes a client crash introduced in 1.23.0-pre.3
/// ClientAnimator.calculateMatrices and LoadAnimator can now be ran at the same time in this version of the game causing an NPE in
/// calculateMatrices if LoadAnimator modifies the Animator field during calculation.
/// This issue usually immediately occurs when the model changes and during character creation.
/// The patch is simply to update this field on the main thread on the client side.
/// Original solution by @rharmonson, modified solution by @Drathon.
/// </summary>
public class DeferredAnimatorLoadingPatches
{
    public static void Patch(string harmonyId)
    {
        new Harmony(harmonyId).Patch(
                AccessTools.Method(typeof(AnimationManager), nameof(AnimationManager.LoadAnimator)),
                transpiler: new HarmonyMethod(AccessTools.Method(typeof(DeferredAnimatorLoadingPatches), "AnimationManager_LoadAnimator_Transpiler"))
            );
    }

    public static void Unpatch(string harmonyId)
    {
        new Harmony(harmonyId).Unpatch(AccessTools.Method(typeof(AnimationManager), nameof(AnimationManager.LoadAnimator)), HarmonyPatchType.Transpiler, harmonyId);
    }

    // Splices
    // this.Animator = api.Side == EnumAppSide.Client ? (IAnimator) ClientAnimator.CreateForEntity(entity, entityShape.Animations, entityShape.Elements, entityShape.JointsById) : (IAnimator) ServerAnimator.CreateForEntity(entity, entityShape.Animations, entityShape.Elements, entityShape.JointsById, requirePosesOnServer);
    // this.CopyOverAnimStates(copyOverAnims, this.Animator);
    // return this.Animator
    // And calls redirect instead.
    // unfortunately it is this complicated because there are goto instructions which point to a specific instruction which when modified breaks the labels.
    internal static IEnumerable<CodeInstruction> AnimationManager_LoadAnimator_Transpiler(IEnumerable<CodeInstruction> insns)
    {
        List<CodeInstruction> result = [];
        var copyOverAnimStates = AccessTools.Method(typeof(AnimationManager), "CopyOverAnimStates", 
            [typeof(RunningAnimation).MakeArrayType(),typeof(IAnimator)]);
        var redirection = AccessTools.Method(typeof(DeferredAnimatorLoadingPatches), "RedirectSetAndCopy");
        var getSide = AccessTools.Method(typeof(ICoreAPI), "get_Side");

        int hIdx = 0;
        foreach (var insn in insns)
        {
            if (hIdx > -1 && hIdx < 2)
            {
                if (hIdx == 0)
                {
                    if (insn.IsLdarg(1))
                    {
                        hIdx = 1;
                        result.Add(insn);
                        continue;
                    }
                }
                else
                {
                    if (insn.Calls(getSide))
                    {
                        hIdx = 2;
                        result.PopLast();
                        continue;
                    }
                }
                hIdx = 0;
            }
            else if (hIdx == 2)
            {
                if (insn.Calls(copyOverAnimStates))
                {
                    hIdx = -1;
                    result.Add(CodeInstruction.LoadArgument(1));
                    result.Add(CodeInstruction.LoadArgument(2));
                    result.Add(CodeInstruction.LoadArgument(3));
                    result.Add(CodeInstruction.LoadArgument(4));
                    result.Add(CodeInstruction.LoadArgument(5));
                    result.Add(new CodeInstruction(OpCodes.Call, redirection));
                    result.Add(new CodeInstruction(OpCodes.Ret));
                    break;
                }
                continue;
            }
            result.Add(insn);
        }
        Console.WriteLine("Patch results");
        foreach (var item in result)
        {
            Console.WriteLine($"{item.opcode}({item.operand})");
        }
        return result;
    }

    internal static IAnimator RedirectSetAndCopy(AnimationManager instance, 
        ICoreAPI api,
        Entity entity,
        Shape entityShape,
        RunningAnimation[] copyOverAnims,
        bool requirePosesOnServer)
    {
        IAnimator newAnimator;
        if (api.Side.IsClient())
        {
            newAnimator = ClientAnimator.CreateForEntity(entity, entityShape.Animations, entityShape.Elements, entityShape.JointsById);
            api.Event.EnqueueMainThreadTask(() =>
            {
                instance.Animator = newAnimator;
                instance.CopyOverAnimStates(copyOverAnims, instance.Animator);
                // If this is not done the head will not be properly animated.
                if(instance.HeadController is PlayerHeadController && entity is EntityPlayer plr)
                {
                    instance.HeadController = new PlayerHeadController(instance,plr,entityShape);
                }
            }, "pml_loadAnimator");
        }
        else
        {
            newAnimator = ServerAnimator.CreateForEntity(entity, entityShape.Animations, entityShape.Elements, entityShape.JointsById, requirePosesOnServer);
            instance.Animator = newAnimator;
            instance.CopyOverAnimStates(copyOverAnims, instance.Animator);
        }
        // It is safe to return the new animator regardless of the calling context at least for now.
        return newAnimator;
    }
}
