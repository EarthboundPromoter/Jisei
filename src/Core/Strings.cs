using System;
using System.Collections.Generic;

namespace Jisei.Core
{
    /// <summary>Every word the mod adds to speech, by key. The game's own text never passes through here.
    /// An override file ("key = value" lines, # for comments) rewords or translates any entry.
    /// After Sleeptalker's Lex.</summary>
    public sealed class Strings
    {
        private static readonly Dictionary<string, string> Defaults = new Dictionary<string, string>
        {
            { "mod.greeting", "Jisei {0}" },
            { "mod.greeting-broken", "Jisei {0}. Parts of the mod did not load." },
            { "sign.plus", "plus" },
            { "sign.minus", "minus" },
            { "slider.value", "{0} of {1}" },
            { "binding.none", "not bound" },
            { "binding.moved", "{0} is now {1}" },
            { "list.and", "{0} and {1}" },
            { "fighter.you", "you" },
            { "fighter.you-at", "you at {0}" },
            { "fighter.new", "new" },
            { "fighter.arrived", "new: {0}" },
            { "fighter.above", "above the board" },
            { "fighter.health", "{0} of {1} health" },
            { "fighter.percent", "{0} percent health" },
            { "fighter.facing-left", "facing left" },
            { "fighter.facing-right", "facing right" },
            { "fighter.armored", "armored" },

            { "action.hits", "hits {0}" },
            { "action.misses", "{0} misses" },
            { "action.no-effect", "no effect" },
            { "action.placed", "at {0}" },
            { "hit.for", "for {0}" },
            { "hit.for-each", "for {0} each" },
            { "hit.then", "then {0}" },
            { "hit.takes", "takes {0}" },
            { "hit.takes-you", "you take {0}" },
            { "hit.left", "{0} left" },
            { "hit.left-you", "you have {0} left" },
            { "hit.shield-broken", "shield broken" },
            { "hit.blocked", "armor holds" },
            { "hit.curse-spent", "curse used up" },
            { "collision.into", "into {0}" },
            { "collision.each", "{0} each" },
            { "collision.both-die", "both die" },
            { "died.one", "dies" },
            { "died.several", "die" },
            { "died.you", "you die" },
            { "move.to", "to {0}" },
            { "move.blocked", "blocked, still at {0}" },
            { "turn.left", "turns left" },
            { "turn.right", "turns right" },
            { "health.up", "heals {0}" },
            { "change.poisoned", "poisoned" },
            { "change.frozen", "frozen" },
            { "change.cursed", "cursed" },
            { "change.shielded", "shielded" },
            { "change.iceimmune", "immune to ice" },
            { "change.revived", "revived" },
            { "cause.poison", "Poison" },
            { "cause.explosion", "explosion" },

            { "intent.waiting", "waiting" },
            { "intent.preparing", "adding a tile" },
            { "intent.movingleft", "moving left" },
            { "intent.movingright", "moving right" },
            { "intent.movingup", "moving up" },
            { "intent.turningleft", "turning left" },
            { "intent.turningright", "turning right" },
            { "intent.attackingleft", "attacking left" },
            { "intent.attackingright", "attacking right" },
            { "intent.aimed", "aimed at {0}" },
            { "intent.no-enemies", "no enemies" },
            { "order.1", "first" },
            { "order.2", "second" },
            { "order.3", "third" },
            { "order.4", "fourth" },
            { "order.5", "fifth" },
            { "order.6", "sixth" },

            { "tile.damage", "{0} damage" },
            { "tile.cooldown", "cooldown {0}" },
            { "tile.ready-in", "ready in {0}" },
            { "tile.level", "level {0} of {1}" },
            { "tile.queued", "{0} queued {1}" },
            { "tile.then", "then" },
            { "tile.readies", "readies {0}" },
            { "tile.none", "no tiles" },
            { "tile.removed", "{0} removed" },
            { "tile.cooling", "cooling down, ready in {0}" },
            { "tile.queue-full", "queue full" },
            { "potion.unusable", "can't be used now" },

            { "cell.empty", "empty" },
            { "cell.warned", "about to be hit" },
            { "cell.lit", "lit" },
            { "cell.trap", "trap" },
            { "cell.bomb", "bomb" },
            { "cell.bomb-ready", "bomb about to explode" },
            { "board.none", "no fight" },
            { "danger.cells", "danger at {0}" },
            { "danger.bombs", "bomb about to explode at {0}" },
            { "lights.cells", "lights at {0}" },

            { "wave.soon", "next wave soon" },
            { "wave.blocked", "next wave blocked" },
            { "special.ready", "ready" },
            { "special.charging", "ready in {0}" },
            { "message.none", "no messages" },
            { "readout.none", "nothing to read" },
            { "coin.one", "1 coin" },
            { "coin.several", "{0} coins" },
            { "pickup.taken", "got {0}" },
            { "marker.at", "{0} at {1}" },
            { "tutorial.queue-picture", "Picture of the attack queue: the bottom tile is {0}, the one above it is {1}" },

            { "tile.placed", "{0} placed" },
            { "tile.taken", "{0} taken" },
            { "tile.gone", "{0} gone" },
            { "tile.chosen", "chosen" },

            { "prompt.hold", "{0}: hold {1}" },
            { "prompt.press", "{0}: {1}" },
            { "prompt.take", "take" },
            { "reward.new-tile", "new tile" },
            { "reward.new-tiles", "new tile: {0}" },
            { "reward.upgrade", "upgrade: {0}" },
            { "reward.slot-empty", "empty slot" },
            { "skull.one", "1 skull" },
            { "skull.several", "{0} skulls" },
            { "price.health", "{0} health" },
            { "price.max-health", "{0} maximum health" },
            { "price.on-sale", "on sale" },
            { "price.cant-afford", "can't afford" },
            { "shop.bought", "bought {0}" },
            { "shop.sold", "sold {0}" },
            { "shop.left", "{0} left" },
            { "shop.locked-slot", "1 locked slot" },
            { "shop.locked-slots", "{0} locked slots" },

            { "camp.you-at", "you at {0}" },
            { "camp.news", "exclamation mark" },
            { "deck.number", "deck {0}" },
            { "stamp.earned", "earned" },
            { "stamp.not-earned", "not earned" },
            { "stamp.new", "new stamp: {0}" },
            { "days.cleared", "days cleared: {0}" },

            { "map.here", "you are here" },
            { "map.reachable", "can travel here" },
            { "map.not-reachable", "can't travel here" },
            { "map.leads-to", "leads to {0}" },
            { "map.covered", "somewhere covered" },
            { "map.going", "going to {0}" },

            { "archive.page", "page {0}" },
            { "quest.completed", "completed" },
            { "quest.open", "not completed" },
            { "quest.hidden", "hidden quest" },

            { "room.number", "room {0}" },
            { "dialogue.says", "{0}: {1}" },
            { "stats.entry", "{0} {1}" },
            { "help.line", "{0}: {1}" },
            { "command.BoardLeft", "board left" },
            { "command.BoardRight", "board right" },
            { "command.BoardFarLeft", "board far left" },
            { "command.BoardFarRight", "board far right" },
            { "command.BoardPlayer", "your cell" },
            { "command.NextIntent", "next enemy" },
            { "command.PreviousIntent", "previous enemy" },
            { "command.NextReadout", "next readout" },
            { "command.PreviousReadout", "previous readout" },
            { "command.OlderMessage", "older message" },
            { "command.NewerMessage", "newer message" },
            { "command.Help", "this list" },

            { "dev.flagged", "Flagged." },
            { "dev.flag-failed", "Flagged, but the picture failed." },

            { "pad.dpad/up", "D-pad up" },
            { "pad.dpad/down", "D-pad down" },
            { "pad.dpad/left", "D-pad left" },
            { "pad.dpad/right", "D-pad right" },
            { "pad.leftStick/up", "left stick up" },
            { "pad.leftStick/down", "left stick down" },
            { "pad.leftStick/left", "left stick left" },
            { "pad.leftStick/right", "left stick right" },
            { "pad.rightStick/up", "right stick up" },
            { "pad.rightStick/down", "right stick down" },
            { "pad.rightStick/left", "right stick left" },
            { "pad.rightStick/right", "right stick right" },
            { "pad.leftStickPress", "left stick press" },
            { "pad.rightStickPress", "right stick press" },

            { "pad.xbox.buttonSouth", "A" },
            { "pad.xbox.buttonEast", "B" },
            { "pad.xbox.buttonWest", "X" },
            { "pad.xbox.buttonNorth", "Y" },
            { "pad.xbox.leftShoulder", "left bumper" },
            { "pad.xbox.rightShoulder", "right bumper" },
            { "pad.xbox.leftTrigger", "left trigger" },
            { "pad.xbox.rightTrigger", "right trigger" },
            { "pad.xbox.select", "View" },
            { "pad.xbox.start", "Menu" },

            { "pad.switch.buttonSouth", "B" },
            { "pad.switch.buttonEast", "A" },
            { "pad.switch.buttonWest", "Y" },
            { "pad.switch.buttonNorth", "X" },
            { "pad.switch.leftShoulder", "L" },
            { "pad.switch.rightShoulder", "R" },
            { "pad.switch.leftTrigger", "ZL" },
            { "pad.switch.rightTrigger", "ZR" },
            { "pad.switch.select", "minus button" },
            { "pad.switch.start", "plus button" },

            { "pad.playstation.buttonSouth", "Cross" },
            { "pad.playstation.buttonEast", "Circle" },
            { "pad.playstation.buttonWest", "Square" },
            { "pad.playstation.buttonNorth", "Triangle" },
            { "pad.playstation.leftShoulder", "L1" },
            { "pad.playstation.rightShoulder", "R1" },
            { "pad.playstation.leftTrigger", "L2" },
            { "pad.playstation.rightTrigger", "R2" },
            { "pad.playstation.select", "Share" },
            { "pad.playstation.start", "Options" },
        };

        private readonly Dictionary<string, string> _overrides = new Dictionary<string, string>();
        private readonly Action<string> _error;

        public Strings(Action<string> error) { _error = error; }

        public int LoadOverrides(IEnumerable<string> lines)
        {
            foreach (var raw in lines)
            {
                var line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) { _error("strings: line without a key: " + line); continue; }
                var key = line.Substring(0, eq).Trim();
                if (!Defaults.ContainsKey(key)) { _error("strings: unknown key " + key); continue; }
                _overrides[key] = line.Substring(eq + 1).Trim();
            }
            return _overrides.Count;
        }

        public bool Has(string key) => Defaults.ContainsKey(key);

        /// <summary>A missing key is logged and speaks as itself: audible, never silent.</summary>
        public string Get(string key, params object[] args)
        {
            if (!Defaults.TryGetValue(key, out var text))
            {
                _error("strings: missing key " + key);
                return key;
            }
            if (_overrides.TryGetValue(key, out var replaced))
            {
                try { return string.Format(replaced, args); }
                catch (FormatException) { _error("strings: bad placeholder in the override for " + key); }
            }
            return string.Format(text, args);
        }
    }
}
