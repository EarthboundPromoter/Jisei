using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine.InputSystem;

namespace Jisei
{
    /// <summary>Keeps the game out of its keyboard-and-mouse scheme, the only one with no focus. Every switch still
    /// goes through the game's own SwitchControlScheme.</summary>
    [HarmonyPatch(typeof(InputManager))]
    internal static class ControlScheme
    {
        /// <summary>The game needs the mouse scheme for the moment it takes to rebind a mouse button.</summary>
        private static bool _rebindingMouse;

        [HarmonyPatch("SwitchControlSchemeBasedOnDevice"), HarmonyPrefix]
        private static bool ByDevice(InputManager __instance, InputAction.CallbackContext context)
        {
            if (!__instance.AllowAutoSwitchControlScheme) return true;
            var device = context.control.device;
            if (device is Mouse) return false;
            if (!(device is Keyboard)) return true;
            // The game drops to keyboard-and-mouse when a key follows a gamepad in combat.
            __instance.SwitchControlScheme(Options.ControlScheme.KeyboardOnly, switchOnlyIfDifferent: true);
            return false;
        }

        [HarmonyPatch(nameof(InputManager.SwitchControlScheme)), HarmonyPrefix]
        private static void AnySwitch(ref Options.ControlScheme controlScheme)
        {
            if (controlScheme == Options.ControlScheme.KeyboardAndMouse && !_rebindingMouse)
                controlScheme = Options.ControlScheme.KeyboardOnly;
        }

        public static bool IsLegacy => Globals.Options.gamepadScheme == Options.ControlScheme.GamepadLegacy;

        /// <summary>An input the mod takes for itself, though the game listens to it too: a key held with the modifiers of
        /// a command, and on the Legacy layout the right stick while the left trigger is held. One let go is still passed
        /// on, or the game would go on moving.</summary>
        public static bool IsForReview(InputAction.CallbackContext context) =>
            !context.canceled && (Commands.Claims(context.control)
                || IsLegacy && context.control.device is Gamepad pad && pad.leftTrigger.isPressed
                && context.control.path.Contains("rightStick"));

        /// <summary>The game's focus and the player's steps. Players can put the steps on the arrows.</summary>
        [HarmonyPatch]
        private static class KeptFromTheGame
        {
            private static IEnumerable<MethodBase> TargetMethods() => new MethodBase[]
            {
                AccessTools.DeclaredMethod(typeof(CombatSceneUINavigationManager), "OnNavigate"),
                AccessTools.DeclaredMethod(typeof(CombatInput), nameof(CombatInput.OnMoveLeft)),
                AccessTools.DeclaredMethod(typeof(CombatInput), nameof(CombatInput.OnMoveRight)),
                AccessTools.DeclaredMethod(typeof(CombatInput), nameof(CombatInput.OnFlip)),
            };

            private static bool Prefix(InputAction.CallbackContext context) => !IsForReview(context);
        }

        [HarmonyPatch(typeof(RebindActionUI), "PerformInteractiveRebind")]
        private static class MouseRebind
        {
            private static void Prefix(RebindActionUI __instance) =>
                _rebindingMouse = __instance.Device == RebindActionUI.DeviceEnum.Mouse;

            private static void Finalizer() => _rebindingMouse = false;
        }
    }
}
