using System.Collections.Generic;

namespace Jisei.Core
{
    /// <summary>Someone on the board, as they were named and placed at that moment.</summary>
    public sealed class Fighter
    {
        public object Id;
        public string Name;
        public int Cell;            // counted from 1; 0 when unknown
        public bool IsPlayer;
    }

    // ---- what happened ----

    /// <summary>One thing that happened to one fighter. The order they are recorded in is the order they happened.</summary>
    public abstract class Fact
    {
        public Fighter Who;
    }

    public enum HitResult { Landed, ShieldBroke, Blocked }

    public sealed class HitFact : Fact
    {
        public int? Left;           // the player's health after it
        public int? Damage;         // null when the game shows a hit with no number
        public HitResult Result;
        public bool CurseSpent;
        public bool Died;
        public bool ByActor;        // dealt by whoever, or whatever, the report is about
        public Fighter Collided;    // the other party, when two fighters were knocked together
    }

    public sealed class MoveFact : Fact
    {
        public int To;
        public bool? FacingRight;   // told with the step when the player wants it
    }

    public sealed class TurnFact : Fact { public bool Right; }

    public enum Change { Poisoned, Frozen, Cursed, Shielded, IceImmune, Died, Revived }

    public sealed class ChangeFact : Fact { public Change Change; }

    public sealed class HealthFact : Fact
    {
        public int Delta;
        public int? Left;           // the player's health after losing some
    }

    /// <summary>An enemy put a tile in its queue.</summary>
    public sealed class ReadyFact : Fact { public TileState Tile; }

    /// <summary>A trap or bomb was put down. It belongs to nobody on the board.</summary>
    public sealed class PlacedFact : Fact { public int Cell; }

    /// <summary>One action and everything it did, or one cause such as poison and everyone it reached.</summary>
    public sealed class ActionReport : SpeechEvent
    {
        public Category Category;
        public Fighter Actor;       // null when nobody did it
        public string What;         // the tile, move or cause; null for plain movement
        public bool Failed;         // the game showed it as having no effect
        public bool Attacks;        // it deals damage, so hitting nobody is a miss
        public readonly List<Fact> Facts = new List<Fact>();
    }

    // ---- what is there now ----

    public sealed class TileState
    {
        public string Name;
        public int? Damage;
        public int Cooldown;
        public int TurnsLeft;
        public int Level;
        public int MaxLevel;
        public bool ShowsLevel;
        public int Place;           // in the queue, from 1; 0 in the hand
        public List<string> Effects = new List<string>();
        public List<string> Details = new List<string>();
        public string Refused;      // why it can't be chosen for what is on offer
    }

    /// <summary>The player put a tile in the queue.</summary>
    public sealed class TileQueued : SpeechEvent
    {
        public string Name;
        public int Place;
    }

    public enum Intent
    {
        None, Waiting, Preparing, MovingLeft, MovingRight, MovingUp, TurningLeft, TurningRight, AttackingLeft, AttackingRight,
    }

    public sealed class FighterState
    {
        public Fighter Who;
        public List<string> Traits = new List<string>();
        public int Health;
        public int MaxHealth;       // 0 when the game shows no health
        public int? HealthPercent;  // for a boss, whose bar has no numbers
        public bool FacingRight;
        public bool Above;          // over the board, not standing on it
        public bool Shield, Armored, Frozen, Poisoned, Cursed;
        public Intent Intent;
        public int Order;           // place in the attack order, from 1; 0 when none is shown
        public List<int> Aimed = new List<int>();
        public List<TileState> Queue = new List<TileState>();
        public bool New;

        public bool Attacks => Intent == Intent.AttackingLeft || Intent == Intent.AttackingRight;
    }

    /// <summary>A cell the player asked about.</summary>
    public sealed class CellRead : SpeechEvent
    {
        public int Number;
        public List<FighterState> Fighters = new List<FighterState>();
        public bool Trap, Bomb, BombReady, Warned, Lit;
        public string Marker;
        public int Coins;
        public List<string> Potions = new List<string>();
    }

    public enum IntentMode { All, Attacks, Off }

    /// <summary>The player's turn starts.</summary>
    public sealed class IntentsShown : SpeechEvent
    {
        public IntentMode Mode;
        public List<FighterState> Enemies = new List<FighterState>();
    }

    /// <summary>Where the player stands, as a fight or a wave begins.</summary>
    public sealed class PlayerPlaced : SpeechEvent
    {
        public int Cell;
        public bool FacingRight;
    }

    /// <summary>One enemy the player asked about.</summary>
    public sealed class IntentRead : SpeechEvent
    {
        public FighterState Enemy;
    }

    /// <summary>Cells the game marks as about to be struck.</summary>
    public sealed class DangerShown : SpeechEvent
    {
        public List<int> Warned = new List<int>();
        public List<int> Bombs = new List<int>();
    }

    /// <summary>Lights came on over cells.</summary>
    public sealed class LightsShown : SpeechEvent
    {
        public List<int> Cells = new List<int>();
    }

    public sealed class WaveShown : SpeechEvent
    {
        public string Text;
        public string Room;
        public bool AnswersKeyPress;
    }

    public sealed class BossRead : SpeechEvent
    {
        public string Name;
        public int? HealthPercent;
        public string Room;
    }

    public sealed class CoinsRead : SpeechEvent { public int Coins; }

    public sealed class SpecialMoveRead : SpeechEvent
    {
        public string Name;
        public int Charge;
        public int Cooldown;
    }

    /// <summary>An earlier message, asked for again. It is already worded.</summary>
    public sealed class MessageRead : SpeechEvent { public string Text; }

    /// <summary>Things dropped on the board, or taken from it. A null name is a coin.</summary>
    public sealed class PickupsChanged : SpeechEvent
    {
        public bool Taken;
        public readonly List<KeyValuePair<string, int>> Items = new List<KeyValuePair<string, int>>();
    }

    public sealed class SkillTriggered : SpeechEvent { public string Name; }

    // ---- the tutorial ----

    public sealed class PanelShown : SpeechEvent
    {
        public string Title;
        public readonly List<PanelPart> Parts = new List<PanelPart>();
    }

    /// <summary>A text, a button, both together, or the picture of the attack queue with its two labels.</summary>
    public sealed class PanelPart
    {
        public string Text;
        public ButtonName Button;
        public string QueueFirst, QueueSecond;
    }

    public sealed class MarkerShown : SpeechEvent
    {
        public string Text;
        public int Cell;
    }
}
