using System.Linq;
using Jisei.Core;
using TileEnums;

namespace Jisei
{
    /// <summary>Reads a tile's facts, including those the game shows only as numbers and pictures on it.</summary>
    internal static class TileReader
    {
        /// <summary>The tile a player's focus is on.</summary>
        public static TileState Read(Tile tile)
        {
            var state = Short(tile);
            var attack = tile.Attack;
            state.Cooldown = attack.Cooldown;
            state.TurnsLeft = tile.TurnsBeforeCharged;
            state.Level = attack.Level;
            state.MaxLevel = attack.MaxLevel;
            // The game hides the level marks while a fight is on.
            state.ShowsLevel = !Board.InFight;
            if (tile.TileContainer is AttackQueueTileContainer && Globals.Hero != null)
                state.Place = Globals.Hero.AttackQueue.TCC.Containers.IndexOf(tile.TileContainer) + 1;

            state.Details.Add(attack.Description);
            if (attack.AttackEffect != AttackEffectEnum.None)
                state.Details.Add(TileEnumsUtils.LocalizedAttackEffectName(attack.AttackEffect) + ": "
                    + TileEnumsUtils.LocalizedAttackEffectDescription(attack.AttackEffect));
            if (attack.TileEffect != TileEffectEnum.None)
                state.Details.Add(TileEnumsUtils.LocalizedTileEffectName(attack.TileEffect) + ": "
                    + TileEnumsUtils.LocalizedTileEffectDescription(attack.TileEffect));
            state.Refused = tile.ExtraInfo;
            return state;
        }

        /// <summary>Name, damage and added effects.</summary>
        public static TileState Short(Tile tile)
        {
            var attack = tile.Attack;
            var state = new TileState { Name = attack.Name, Damage = attack.HasValue ? attack.Value : (int?)null };
            if (attack.AttackEffect != AttackEffectEnum.None)
                state.Effects.Add(TileEnumsUtils.LocalizedAttackEffectName(attack.AttackEffect));
            if (attack.TileEffect != TileEffectEnum.None)
                state.Effects.Add(TileEnumsUtils.LocalizedTileEffectName(attack.TileEffect));
            return state;
        }
    }
}
