using Jisei.Core;
using UINavigation;

namespace Jisei
{
    /// <summary>What each kind of thing the focus can land on is, outside the menus. Those not named here say all they
    /// have in their tooltip.</summary>
    internal static class Targets
    {
        public static bool Describe(INavigationTarget target, FocusChanged e)
        {
            switch (target)
            {
                case HeroSelectorFrame _: Camp.DescribeHero(e); break;
                case DaySelection day: Camp.DescribeDay(day, e); break;
                case HeroStampUI stamp: Camp.DescribeStamp(stamp, e); break;
                case MyButton button: DescribeButton(button, e); break;
                case MapLocation place: MapReader.Describe(place, e); break;
                case NewTilePedestal pedestal: Rewards.Describe(pedestal, e); break;
                case ShopItemUI item: Shops.Describe(item, e); break;
                case TabsButton tab: Archive.Describe(tab, e); break;
                case TileArchiveSlot slot: Archive.Describe(slot, e); break;
                case Potion potion: DescribePotion(potion, e); break;
                case InfoBoxActivatorWithFrame frame when frame.GetComponentInParent<Potion>() is Potion potion && potion != null:
                    DescribePotion(potion, e);
                    break;
                case QuestUI quest: Archive.Describe(quest, e); break;
                default: return false;
            }
            // It repeats what was just read from the thing itself.
            e.Tooltip = null;
            return true;
        }

        /// <summary>Its tooltip has the name in capitals.</summary>
        private static void DescribePotion(Potion potion, FocusChanged e)
        {
            e.Parts.Add(potion.Name);
            if (e.NoteKey != null) e.Parts.Add(new Phrase(e.NoteKey));
            e.Details.Add(potion.Description);
        }

        private static void DescribeButton(MyButton button, FocusChanged e)
        {
            var decks = button.GetComponentInParent<StartingDeckSelection>();
            if (decks != null)
            {
                Camp.DescribeDeck(decks, e);
                return;
            }
            // The button that sells a potion has only a picture, and its words in a tooltip.
            var label = Prompts.Label(button);
            e.Parts.Add(string.IsNullOrEmpty(label) ? button.InfoBoxText : label);
        }
    }
}
