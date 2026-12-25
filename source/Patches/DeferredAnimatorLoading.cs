using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace PlayerModelLib;

// LoadAnimator assigns the animator before its element weights are loaded. If it runs on a worker
// thread, the main thread can render the animator too early, and ClientAnimator.calculateMatrices
// throws a NullReferenceException.
public static class DeferredAnimatorLoading
{
    public sealed record DeferredAnimator(IAnimationManager Manager, IAnimator Animator);

    [ThreadStatic]
    private static List<DeferredAnimator>? _captured;

    public static void Patch(string harmonyId)
    {
        new Harmony(harmonyId).Patch(
                AccessTools.Method(typeof(AnimationManager), nameof(AnimationManager.LoadAnimator)),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(DeferredAnimatorLoading), nameof(AnimationManager_LoadAnimator)))
            );
        new Harmony(harmonyId).Patch(
                AccessTools.Method(typeof(AnimationCache), "InitManager"),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(DeferredAnimatorLoading), nameof(AnimationCache_InitManager)))
            );
        new Harmony(harmonyId).Patch(
                AccessTools.Method(typeof(EntityHeadController), "GetPose"),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(DeferredAnimatorLoading), nameof(EntityHeadController_GetPose)))
            );
    }

    public static void Unpatch(string harmonyId)
    {
        new Harmony(harmonyId).Unpatch(AccessTools.Method(typeof(AnimationManager), nameof(AnimationManager.LoadAnimator)), HarmonyPatchType.Prefix, harmonyId);
        new Harmony(harmonyId).Unpatch(AccessTools.Method(typeof(AnimationCache), "InitManager"), HarmonyPatchType.Prefix, harmonyId);
        new Harmony(harmonyId).Unpatch(AccessTools.Method(typeof(EntityHeadController), "GetPose"), HarmonyPatchType.Prefix, harmonyId);
    }

    public static List<DeferredAnimator> Capture(Action action)
    {
        List<DeferredAnimator> captured = [];
        _captured = captured;
        try
        {
            action();
        }
        finally
        {
            _captured = null;
        }
        return captured;
    }

    // Call only from the main thread, otherwise the animator can change in the middle of a frame.
    public static void Apply(List<DeferredAnimator> animators)
    {
        foreach ((IAnimationManager manager, IAnimator animator) in animators)
        {
            manager.CopyOverAnimStates(manager.Animator?.Animations!, animator);
            manager.Animator = animator;
        }
    }

    private static bool AnimationManager_LoadAnimator(AnimationManager __instance, ref IAnimator? __result, ICoreAPI api, Entity entity, Shape? entityShape, bool requirePosesOnServer, string[] disableElements, string[] requireJointsForElements)
    {
        List<DeferredAnimator>? captured = _captured;
        if (captured == null || entityShape == null) return true;

        __instance.Init(entity.Api, entity);

        _captured = null;
        try
        {
            // The temporary manager takes the assignment instead of the one being rendered.
            __result = new AnimationManager(entity).LoadAnimator(api, entity, entityShape, null!, requirePosesOnServer, disableElements, requireJointsForElements);
            if (__result != null) captured.Add(new(__instance, __result));
        }
        finally
        {
            _captured = captured;
        }

        return false;
    }

    // On a cache hit the animator is assigned without calling LoadAnimator.
    private static bool AnimationCache_InitManager(ref IAnimationManager __result, ICoreAPI api, IAnimationManager manager, Entity entity, Shape? entityShape, RunningAnimation[] copyOverAnims, bool requirePosesOnServer, string[] disableElements, string[] requireJointsForElements)
    {
        if (_captured == null || entityShape == null) return true;

        manager.LoadAnimator(api, entity, entityShape, copyOverAnims, requirePosesOnServer, disableElements, requireJointsForElements);
        __result = manager;
        return false;
    }

    // A new head controller looks up its poses once, before the new animator is assigned.
    // Take them from the new animator, otherwise the head stops following the camera.
    private static bool EntityHeadController_GetPose(IAnimationManager ___animationManager, EntityAgent ___entity, string name, ref ElementPose? __result)
    {
        IAnimator? animator = _captured?.FindLast(entry => entry.Manager == ___animationManager)?.Animator;
        if (animator == null) return true;

        __result = animator.GetPosebyName(name) ?? throw new InvalidOperationException($"[Head Controller] Entity '{___entity.Code}' shape does not have '{name}' element.");
        return false;
    }
}
