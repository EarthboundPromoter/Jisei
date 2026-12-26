using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Jisei.Core;
using UINavigation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Jisei
{
    /// <summary>Listens for the game's own focus. What happens during a frame is noted here and read once at its end,
    /// so the text is final and a page opening with an item selected is one message.</summary>
    internal static class Focus
    {
        private static INavigationTarget _landedOn;
        private static string _landedTooltip;
        private static MenuPage _openedPage;
        private static string _openedPlace;
        private static OptionsMenuItem _changed;

        private static bool _selecting;
        private static string _tooltip;

        // In a fight the game also moves focus by itself, and puts another tile where the focus already is.
        private static INavigationTarget _current;
        private static object _toldInHand;
        private static int _inputFrame = -1, _submitFrame = -1;
        private static bool _byInput;
        private static bool _tileMayHaveChanged;
        private static bool _follows;
        private static int _followFrame = -2, _toldFrame = -1;
        private static INavigationTarget _told;

        // Of a screen that has just opened: said in front of what the focus lands on first.
        private static readonly List<object> _headings = new List<object>();
        private static bool _landingIsComing;

        public static void PageOpened(MenuPage page) => _openedPage = page;
        public static void PlaceShown(string place) => _openedPlace = place;
        public static void Changed(OptionsMenuItem item) => _changed = item;

        /// <summary>Drops a landing that the game made only as a side effect.</summary>
        public static void Forget() => _landedOn = null;

        /// <summary>The player's turn starts. A tile that came under the focus while the turn ran is told now.</summary>
        public static void Settle() => _tileMayHaveChanged = true;

        /// <summary>The key press was just answered. Where it leaves the focus is told after that, not over it.</summary>
        public static void Follow()
        {
            _follows = true;
            _followFrame = Time.frameCount;
        }

        /// <summary>A screen opened. If nothing takes the focus in this frame, its heading is said alone.</summary>
        public static void Heading(params object[] parts) => _headings.AddRange(parts);

        /// <summary>For the name of a place, which comes before what is offered there.</summary>
        public static void HeadingFirst(params object[] parts) => _headings.InsertRange(0, parts);

        /// <summary>The player turned to something the focus will reach only a few frames later.</summary>
        public static void HeadingForNextLanding(params object[] parts)
        {
            _headings.Clear();
            _headings.AddRange(parts);
            _landingIsComing = true;
        }

        /// <summary>What the focus does in this frame answers a key press.</summary>
        public static void ByPlayer() => _byInput = true;

        /// <summary>The focused thing became another without the focus moving, or a press left it as it was.</summary>
        public static void Retell(System.Func<INavigationTarget, bool> isAbout, bool cuts = true)
        {
            if (_current == null || _current is UnityEngine.Object gone && gone == null || !isAbout(_current)) return;
            _landedOn = _current;
            _landedTooltip = null;
            _byInput |= cuts;
        }

        /// <summary>The pause menu takes the focus, and gives it back without selecting anything again.</summary>
        [HarmonyPatch(typeof(PauseMenu))]
        private static class Paused
        {
            private static INavigationTarget _before;
            private static object _heldBefore;

            [HarmonyPatch("PauseGame"), HarmonyPrefix]
            private static void Pauses()
            {
                _before = _current;
                _heldBefore = _toldInHand;
            }

            [HarmonyPatch(nameof(PauseMenu.ResumeGame)), HarmonyPostfix]
            private static void Resumes()
            {
                _landedOn = null;
                _current = _before;
                _toldInHand = _heldBefore;
                _before = null;
                _heldBefore = null;
                // Says where the player is again.
                Retell(target => true);
            }
        }

        /// <summary>Nothing has the focus any more.</summary>
        public static void Leave()
        {
            _current = null;
            _toldInHand = null;
            _tileMayHaveChanged = false;
        }

        [HarmonyPatch(typeof(NavigationScreen), nameof(NavigationScreen.Deactivate))]
        private static class ScreenLeft
        {
            private static void Prefix(NavigationScreen __instance)
            {
                if (_current != null && __instance.CurrentGroup != null && ReferenceEquals(__instance.CurrentGroup.SelectedTarget, _current))
                    Leave();
            }
        }

        /// <summary>The focused slot holds something other than what was last said.</summary>
        private static bool HoldsAnotherTile() =>
            _current is TileContainer slot && slot != null && !ReferenceEquals(InHand(slot), _toldInHand)
            // The slot a tile has just left is filled again a moment later, and that is told instead.
            && (slot.Tile != null || TilesManager.Instance.hand.TCC.NTiles == 0);

        private static object InHand(TileContainer slot) => slot.Tile != null ? (object)slot.Tile : slot;

        public static void Report()
        {
            if (Board.InFight && Board.TurnInProgress && !_byInput && (_landedOn != null || _tileMayHaveChanged))
            {
                // Told when the turn is over, if it still holds.
                _landedOn = null;
                _tileMayHaveChanged = true;
            }
            bool swapped = false;
            if (_landedOn == null && _tileMayHaveChanged && !(Board.InFight && Board.TurnInProgress && !_byInput))
            {
                swapped = HoldsAnotherTile();
                if (swapped) _landedOn = _current;
            }
            if (!(Board.InFight && Board.TurnInProgress)) _tileMayHaveChanged = false;
            // After a tile moves, the game can select what it has just selected once more in the next frame, or the same
            // tile in another slot.
            bool settling = Time.frameCount - _followFrame <= 1 && _inputFrame <= _followFrame;
            if (settling && _toldFrame >= _followFrame && _landedOn != null
                && (_landedOn is TileContainer again ? ReferenceEquals(InHand(again), _toldInHand) : ReferenceEquals(_landedOn, _told)))
                _landedOn = null;
            bool waits = (OutsideMenus() || swapped) && !_byInput || _follows || settling;
            bool brief = waits || swapped || Time.frameCount - _submitFrame <= 1;
            _byInput = false;

            var target = _landedOn;
            var tooltip = _landedTooltip;
            var page = _openedPage;
            var place = _openedPlace;
            var changed = _changed;
            _landedOn = null;
            _landedTooltip = null;
            _openedPage = null;
            _openedPlace = null;
            _changed = null;

            // The game can destroy what it selected within the same frame.
            if (target is UnityEngine.Object obj && obj == null) target = null;
            if (page != null && !page.isActiveAndEnabled) page = null;

            var headings = new List<object>();
            if (target != null || page != null || !_landingIsComing)
            {
                headings.AddRange(_headings);
                _headings.Clear();
                _landingIsComing = false;
            }

            if (target != null || page != null)
            {
                _follows = false;
                _told = target;
                _toldFrame = Time.frameCount;
                _toldInHand = target is TileContainer held ? InHand(held) : null;
                Speech.Raise(() =>
                {
                    var e = new FocusChanged { Place = place, Tooltip = tooltip, Waits = waits, Headings = headings };
                    if (target is TileContainer slot)
                    {
                        e.Tooltip = null;
                        e.Brief = brief;
                        if (slot.Tile != null) e.Tile = TileReader.Read(slot.Tile);
                        else e.NoteKey = "tile.none";
                        if (slot is EventTileContainer && slot.Tile != null) e.Parts.Add(new Phrase("tile.chosen"));
                        return e;
                    }
                    if (target is Potion potion && !potion.AllowedModes.Contains(CombatSceneManager.Instance.CurrentMode))
                        e.NoteKey = "potion.unusable";
                    if (page != null) MenuReader.ReadPage(page, e);
                    if (target is OptionsMenuItem item) e.Item = MenuReader.ReadItem(item);
                    else if (target != null && !Targets.Describe(target, e) && string.IsNullOrEmpty(tooltip))
                        Plugin.Log.LogWarning("[focus] nothing to say for " + target.GetType().Name);
                    return e;
                });
            }
            else if (changed != null && changed.isActiveAndEnabled)
                Speech.Raise(() => new ItemChanged { Item = MenuReader.ReadItem(changed) });
            else if (headings.Count > 0)
                Speech.Raise(() =>
                {
                    var alone = new Told { Sentences = true };
                    alone.Parts.AddRange(headings);
                    return alone;
                });
        }

        /// <summary>There the game moves the focus by itself, often while something is being told.</summary>
        private static bool OutsideMenus() => CombatSceneManager.Instance != null && InputManager.Instance != null
            && !InputManager.Instance.CurrentActionMapIsMenu;

        private static void Landed(INavigationTarget target)
        {
            _landedOn = target;
            _landedTooltip = _tooltip;
            _current = target;
            _byInput |= Time.frameCount - _inputFrame <= 1 || _landingIsComing;
        }

        private static void HandUpdated()
        {
            _tileMayHaveChanged = true;
            _byInput |= Time.frameCount - _inputFrame <= 1;
        }

        /// <summary>The game builds a new EventsManager with each scene, so this subscribes to each one as it wakes.
        /// The subscription dies with it.</summary>
        [HarmonyPatch(typeof(EventsManager), "Awake")]
        private static class Subscribe
        {
            private static void Postfix(EventsManager __instance)
            {
                if (EventsManager.Instance != __instance) return;
                _headings.Clear();
                _landingIsComing = false;
                __instance.NavigationTargetChanged.AddListener(Landed);
                __instance.HandStateWasUpdated.AddListener(HandUpdated);
            }
        }

        /// <summary>The player's own moves of the focus, as against the game's.</summary>
        [HarmonyPatch]
        private static class PlayerMoves
        {
            private static IEnumerable<MethodBase> TargetMethods() => new[]
            {
                "ProcessTileNavigationInput", "ProcessNextNavigation", "ProcessPrevNavigation",
                nameof(CombatSceneUINavigationManager.SwapQueueUp), nameof(CombatSceneUINavigationManager.SwapQueueDown),
                nameof(CombatSceneUINavigationManager.OnTileGrab), nameof(CombatSceneUINavigationManager.OnTileSubmit), "OnNavigate",
            }.Select(name => AccessTools.DeclaredMethod(typeof(CombatSceneUINavigationManager), name));

            private static void Prefix(object[] __args)
            {
                // Letting a key go comes here too, and a quick tap ends in the very next frame. That is no new move.
                if (__args.Any(a => a is InputAction.CallbackContext context
                    && (!context.performed || ControlScheme.IsForReview(context)))) return;
                _inputFrame = Time.frameCount;
                _follows = false;
            }
        }

        /// <summary>After a tile goes, another takes its place in the hand or the queue without focus moving.</summary>
        [HarmonyPatch(typeof(CombatSceneUINavigationManager), nameof(CombatSceneUINavigationManager.OnTileSubmit))]
        private static class Submitted
        {
            private static void Postfix(InputAction.CallbackContext context)
            {
                if (!context.performed) return;
                _submitFrame = Time.frameCount;
                HandUpdated();
            }
        }

        /// <summary>A tooltip belongs to the landing only if the game opened it while selecting the target.</summary>
        [HarmonyPatch(typeof(UINavigationHelper), nameof(UINavigationHelper.SelectNewTarget))]
        private static class Selecting
        {
            private static void Prefix()
            {
                _selecting = true;
                _tooltip = null;
            }

            private static void Finalizer() => _selecting = false;
        }

        [HarmonyPatch(typeof(InfoBox), nameof(InfoBox.SetText))]
        private static class TooltipText
        {
            private static void Postfix(string text)
            {
                if (_selecting) _tooltip = text;
            }
        }
    }
}
