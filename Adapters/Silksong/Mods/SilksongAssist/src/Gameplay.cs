using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using GlobalEnums;

namespace SilkAssist
{
    // All gates are read at use time. Never change progression or consume the game's
    // own debug flags, and leave hazard respawn and normal hit reactions in place.
    internal static class GameplayHooks
    {
        private static Harmony hooks;

        internal static void Install()
        {
            hooks = new Harmony(Assist.Id);
            Prefix(typeof(PlayerData), nameof(PlayerData.TakeHealth), nameof(AllowHealthLoss));
            Prefix(typeof(HeroController), nameof(HeroController.CriticalDamage), nameof(AllowCritical));
            Prefix(typeof(HeroController), nameof(HeroController.WillDamageCauseDeath), nameof(DeathCheck));
            Prefix(typeof(InputHandler), "SetCursorEnabled", nameof(CursorOverride));
            RewriteCheck(nameof(HeroController.CanDoubleJump), nameof(JumpCheck));
            RewriteCheck(nameof(HeroController.CanDash), nameof(DashCheck));
            RewriteCheck(nameof(HeroController.DashCooldownReady), nameof(CooldownCheck));
        }

        internal static void Remove()
        {
            hooks?.UnpatchSelf();
            hooks = null;
        }

        private static void Prefix(Type type, string method, string handler)
        {
            hooks.Patch(AccessTools.Method(type, method), prefix: new HarmonyMethod(typeof(GameplayHooks), handler));
        }

        private static void RewriteCheck(string method, string handler)
        {
            hooks.Patch(AccessTools.Method(typeof(HeroController), method),
                transpiler: new HarmonyMethod(typeof(GameplayHooks), handler));
        }

        private static bool Protect(HeroController hero) =>
            Assist.Active(Feature.Health) && hero && hero == HeroController.UnsafeInstance &&
            hero.playerData != null && hero.playerData.health > 0;

        private static bool AllowHealthLoss(PlayerData __instance, int __0)
        {
            if (__0 <= 0 || !Assist.Active(Feature.Health)) return true;
            var hero = HeroController.UnsafeInstance;
            return !hero || hero.playerData != __instance || __instance.health <= 0;
        }

        private static bool AllowCritical(HeroController __instance) => !Protect(__instance);

        private static bool DeathCheck(HeroController __instance, ref bool __result)
        {
            if (!Protect(__instance)) return true;
            __result = false;
            return false;
        }

        private static void CursorOverride(ref bool __0)
        {
            if (Assist.NeedsMouse) __0 = true;
        }

        // Override only the *result* of these field reads in the two capability
        // checks. Even a save triggered during a jump sees the real unlock flags.
        private static bool JumpUnlocked(bool normal) => normal || Assist.Active(Feature.Jumps);
        private static bool JumpSpent(bool normal) => normal && !Assist.Active(Feature.Jumps);
        private static bool DashSpent(bool normal) => normal && !Assist.Active(Feature.Energy);
        private static float Cooldown(float normal) => Assist.Active(Feature.Energy) ? 0f : normal;

        private static IEnumerable<CodeInstruction> JumpCheck(IEnumerable<CodeInstruction> instructions) =>
            AdjustReads(instructions, (typeof(PlayerData), "hasDoubleJump", nameof(JumpUnlocked)),
                (typeof(HeroController), "doubleJumped", nameof(JumpSpent)));

        private static IEnumerable<CodeInstruction> DashCheck(IEnumerable<CodeInstruction> instructions) =>
            AdjustReads(instructions, (typeof(HeroController), "airDashed", nameof(DashSpent)),
                (typeof(HeroController), "dashCooldownTimer", nameof(Cooldown)));

        private static IEnumerable<CodeInstruction> CooldownCheck(IEnumerable<CodeInstruction> instructions) =>
            AdjustReads(instructions, (typeof(HeroController), "dashCooldownTimer", nameof(Cooldown)));

        private static IEnumerable<CodeInstruction> AdjustReads(IEnumerable<CodeInstruction> instructions,
            params (Type Owner, string Field, string Method)[] changes)
        {
            var seen = new HashSet<string>();
            foreach (var code in instructions)
            {
                yield return code;
                if (code.opcode != OpCodes.Ldfld || !(code.operand is FieldInfo field)) continue;
                foreach (var change in changes)
                {
                    if (field.DeclaringType != change.Owner || field.Name != change.Field) continue;
                    seen.Add(change.Field);
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(GameplayHooks), change.Method));
                }
            }
            foreach (var change in changes)
                if (!seen.Contains(change.Field))
                    throw new MissingFieldException(change.Owner.FullName, change.Field);
        }
    }
}
