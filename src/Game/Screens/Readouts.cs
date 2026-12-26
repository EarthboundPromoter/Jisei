using System.Collections.Generic;
using System.Linq;
using Jisei.Core;
using UnityEngine;

namespace Jisei
{
    /// <summary>What stands on the screen without focus, outside fights. Combat has its own list in Review.</summary>
    internal static class Readouts
    {
        public static List<SpeechEvent> List()
        {
            var list = new List<SpeechEvent>();
            void Add(params object[] parts) => list.Add(new Told(parts) { AnswersKeyPress = true });

            foreach (var line in EndOfRun.Lines()) Add(line);
            foreach (var line in Archive.StatsLines()) Add(line);

            bool alive = Globals.Hero != null && Globals.Hero.IsAlive;
            Add(Progression.Instance.CurrentLocation.Name, RoomNumber());
            // The camp hides the health bar until a hero is being chosen.
            if (alive && Globals.Hero.AgentCombatInfo.gameObject.activeInHierarchy) Add(Health());
            if (!Camp.Here && !Globals.Tutorial) Add(Shops.Money(Currency.Coins));
            if (Camp.Here || Board.Room is ShopRoom) Add(Shops.Money(Currency.Skulls));
            var upgrade = Rewards.OnOffer();
            if (upgrade != null) list.Add(upgrade);
            int locked = Shops.LockedSlots();
            if (locked > 0) Add(locked == 1 ? new Phrase("shop.locked-slot") : new Phrase("shop.locked-slots", locked));
            var scores = Scores();
            if (scores != null) list.Add(scores);
            foreach (var prompt in Prompts.OnScreen()) Add(prompt);
            return list;
        }

        public static Phrase Health() => new Phrase("fighter.health", Globals.Hero.AgentStats.HP, Globals.Hero.AgentStats.maxHP);

        /// <summary>How far through this place, as the row of dots shows it. Null when there is no row.</summary>
        public static Phrase RoomNumber()
        {
            var room = Board.Room;
            var place = Progression.Instance.CurrentLocation;
            if (room == null || !room.microMapLocation.showInMicroMap) return null;
            int all = 0, number = 0;
            for (int i = 0; i < place.NRooms; i++)
            {
                if (!place.GetRoom(i).microMapLocation.showInMicroMap) continue;
                all++;
                if (i <= room.IndexInLocation) number++;
            }
            return all < 2 ? null : new Phrase("room.number", new Counted { Text = number + "/" + all });
        }

        public static Phrase Score(ScoreUI score) => new Phrase("dialogue.says", score.textTMPro.text, score.valueTMPro.text);

        /// <summary>The scores at the edge of the screen: the best ones in the camp, this run's afterwards.</summary>
        public static Told Scores()
        {
            var parts = Object.FindObjectsOfType<ScoreUI>().Where(s => s.textTMPro.gameObject.activeInHierarchy)
                .OrderByDescending(s => s.transform.position.y).Select(s => (object)Score(s)).ToArray();
            return parts.Length == 0 ? null : new Told(parts) { AnswersKeyPress = true };
        }
    }
}
