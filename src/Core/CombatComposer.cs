using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Jisei.Core
{
    /// <summary>Combat, tutorial and readout wording.</summary>
    public sealed partial class Composer
    {
        private static readonly Regex Fraction = new Regex(@"(\d+)\s*/\s*(\d+)");

        private bool ComposeCombat(SpeechEvent e, List<Message> messages)
        {
            switch (e)
            {
                case ActionReport report: Add(messages, report.Category, Action(report), false); break;
                case CellRead cell: Add(messages, Category.Review, Cell(cell), true); break;
                case IntentsShown shown: ComposeIntents(shown, messages); break;
                case PlayerPlaced placed:
                    Add(messages, Category.Wave, _strings.Get("fighter.you-at", placed.Cell) + ", " + Facing(placed.FacingRight), false);
                    break;
                case IntentRead read:
                    Add(messages, Category.Review,
                        read.Enemy == null ? _strings.Get("intent.no-enemies") : IntentLine(read.Enemy, true), true);
                    break;
                case DangerShown danger:
                    Add(messages, Category.Hazard, Join(". ", new[]
                    {
                        danger.Warned.Count == 0 ? "" : _strings.Get("danger.cells", Numbers(danger.Warned)),
                        danger.Bombs.Count == 0 ? "" : _strings.Get("danger.bombs", Numbers(danger.Bombs)),
                    }), false);
                    break;
                case LightsShown lights:
                    Add(messages, Category.Hazard, _strings.Get("lights.cells", Numbers(lights.Cells)), false);
                    break;
                case WaveShown wave:
                    Add(messages, wave.AnswersKeyPress ? Category.Review : Category.Wave,
                        Join(", ", new[] { OutOf(wave.Text), _markup.Clean(wave.Room) }), wave.AnswersKeyPress);
                    break;
                case BossRead boss:
                    Add(messages, Category.Review, Join(", ", new[]
                    {
                        _markup.Clean(boss.Name), Percent(boss.HealthPercent), _markup.Clean(boss.Room),
                    }), true);
                    break;
                case CoinsRead coins:
                    Add(messages, Category.Review, Coins(coins.Coins), true);
                    break;
                case SpecialMoveRead move:
                    Add(messages, Category.Review, Join(", ", new[]
                    {
                        _markup.Clean(move.Name),
                        move.Charge >= move.Cooldown
                            ? _strings.Get("special.ready")
                            : _strings.Get("special.charging", move.Cooldown - move.Charge),
                    }), true);
                    break;
                case MessageRead message: Add(messages, Category.Review, message.Text, true); break;
                case TileQueued queued:
                    Add(messages, Category.Review,
                        _strings.Get("tile.queued", _markup.Clean(queued.Name), Order(queued.Place)), true);
                    break;
                case PickupsChanged pickups: Add(messages, Category.Pickup, Pickups(pickups), false); break;
                case SkillTriggered skill: Add(messages, Category.Skill, _markup.Clean(skill.Name), false); break;
                case PanelShown panel: Add(messages, Category.Dialogue, Panel(panel), false); break;
                case MarkerShown marker:
                    Add(messages, Category.Dialogue,
                        _strings.Get("marker.at", _markup.Clean(marker.Text), marker.Cell), false);
                    break;
                default: return false;
            }
            return true;
        }

        // ---- actions ----

        /// <summary>Everything one action did to one fighter.</summary>
        private sealed class Section
        {
            public Fighter Who;
            public readonly List<Fact> Facts = new List<Fact>();
            public bool StartsWithHit => Facts.Count > 0 && Facts[0] is HitFact hit && hit.ByActor && hit.Collided == null;
        }

        /// <summary>Two fighters knocked together: the one pushed, and the one in the way.</summary>
        private sealed class CollisionFact : Fact
        {
            public HitFact Mover;
            public HitFact Struck;
        }

        private string Action(ActionReport report)
        {
            var clauses = new List<string>();
            var sections = Sections(report);
            bool hitAnyone = sections.Any(s => s.StartsWithHit);
            bool verbNext = false;

            // Those with the same result are told together.
            var told = new HashSet<Section>();
            foreach (var section in sections)
            {
                if (!told.Add(section)) continue;
                bool isActor = Same(section.Who, report.Actor);
                if (section.StartsWithHit)
                {
                    var result = Result(section, false);
                    var alike = sections.Where(s => !told.Contains(s) && s.StartsWithHit && Result(s, false) == result).ToList();
                    foreach (var other in alike) told.Add(other);
                    if (clauses.Count == 0) verbNext = true;
                    var names = alike.Count == 0
                        ? Name(section.Who)
                        : Listed(alike.Prepend(section).Select(s => CellOrName(s.Who)));
                    clauses.Add(_strings.Get("action.hits", names) + (alike.Count == 0 ? result : Result(section, true)));
                }
                else
                {
                    var pieces = Join(", ", Pieces(section, 0, false));
                    if (pieces.Length > 0) clauses.Add(isActor || NamesYou(section) ? pieces : Name(section.Who) + " " + pieces);
                }
            }
            foreach (var fact in report.Facts)
                if (fact is PlacedFact placed) clauses.Add(_strings.Get("action.placed", placed.Cell));

            var what = _markup.Clean(report.What);
            if (what.Length > 0)
            {
                if (report.Failed && !hitAnyone) clauses.Insert(0, _strings.Get("action.no-effect"));
                else if (report.Attacks && !hitAnyone)
                {
                    what = _strings.Get("action.misses", what);
                    verbNext = false;
                }
            }
            var line = Join(", ", clauses);
            if (what.Length > 0) line = line.Length == 0 ? what : what + (verbNext ? " " : ", ") + line;
            if (line.Length == 0) return "";
            if (report.Actor == null || report.Actor.IsPlayer) return line;
            return Name(report.Actor) + (what.Length > 0 ? ", " : " ") + line;
        }

        /// <summary>One section per fighter in the order they were first touched, except that whoever acted comes
        /// first, so that a bare "to 5" can only mean them.</summary>
        private static List<Section> Sections(ActionReport report)
        {
            var sections = new List<Section>();
            foreach (var fact in PairCollisions(report.Facts))
            {
                if (fact.Who == null) continue;
                var section = sections.Find(s => Same(s.Who, fact.Who));
                if (section == null) sections.Add(section = new Section { Who = fact.Who });
                section.Facts.Add(fact);
            }
            foreach (var section in sections)
            {
                DropStepsBetween(section);
                // Some attacks move their target before the blow lands. The blow is still told first.
                int blow = section.Facts.FindIndex(x => x is HitFact hit && hit.ByActor && hit.Collided == null);
                if (blow <= 0) continue;
                var first = section.Facts[blow];
                section.Facts.RemoveAt(blow);
                section.Facts.Insert(0, first);
            }
            sections.RemoveAll(s => s.Facts.Count == 0);
            int actor = sections.FindIndex(s => Same(s.Who, report.Actor));
            if (actor > 0)
            {
                var own = sections[actor];
                sections.RemoveAt(actor);
                sections.Insert(0, own);
            }
            return sections;
        }

        /// <summary>The game hits the one in the way first, then the one that was pushed.</summary>
        private static List<Fact> PairCollisions(List<Fact> facts)
        {
            var result = new List<Fact>(facts);
            for (int i = 0; i < result.Count; i++)
            {
                if (!(result[i] is HitFact struck) || struck.Collided == null) continue;
                int other = result.FindIndex(i + 1, f => f is HitFact hit && hit.Collided != null
                    && Same(hit.Who, struck.Collided) && Same(hit.Collided, struck.Who));
                if (other < 0) continue;
                var mover = (HitFact)result[other];
                result.RemoveAt(other);
                result[i] = new CollisionFact { Who = mover.Who, Mover = mover, Struck = struck };
            }
            return result;
        }

        /// <summary>Only where a movement ends matters, and one that ends where it began didn't happen.</summary>
        private static void DropStepsBetween(Section section)
        {
            int cell = section.Facts[0].Who.Cell;
            for (int i = 0; i < section.Facts.Count; i++)
            {
                if (!(section.Facts[i] is MoveFact move)) continue;
                if (i + 1 < section.Facts.Count && section.Facts[i + 1] is MoveFact || move.To == cell) section.Facts.RemoveAt(i--);
                else cell = move.To;
            }
        }

        /// <summary>What follows "hits Ashigaru 5".</summary>
        private string Result(Section section, bool several)
        {
            var hit = (HitFact)section.Facts[0];
            var pieces = new List<string>();
            var damage = "";
            if (hit.Result == HitResult.ShieldBroke) pieces.Add(_strings.Get("hit.shield-broken"));
            else if (hit.Result == HitResult.Blocked) pieces.Add(_strings.Get("hit.blocked"));
            else if (hit.Damage.HasValue) damage = _strings.Get(several ? "hit.for-each" : "hit.for", hit.Damage.Value);
            pieces.Add(Left(section, 0));
            pieces.AddRange(AfterHit(hit, several));
            pieces.AddRange(Pieces(section, 1, several));
            var rest = Join(", ", pieces);
            return (damage.Length > 0 ? " " + damage : "") + (rest.Length > 0 ? ", " + rest : "");
        }

        /// <summary>The player's health, after the last thing in the section that took any.</summary>
        private string Left(Section section, int at)
        {
            int? Of(Fact fact) => fact is HitFact hit ? hit.Left : fact is HealthFact health ? health.Left : null;
            var left = Of(section.Facts[at]);
            return left == null || section.Facts.FindLastIndex(f => Of(f) != null) != at ? "" : _strings.Get("hit.left", left.Value);
        }

        private IEnumerable<string> AfterHit(HitFact hit, bool several)
        {
            if (hit.CurseSpent) yield return _strings.Get("hit.curse-spent");
            if (hit.Died) yield return Dies(hit.Who, several);
        }

        private string Dies(Fighter who, bool several) =>
            _strings.Get(several ? "died.several" : who.IsPlayer ? "died.you" : "died.one");

        private IEnumerable<string> Pieces(Section section, int from, bool several)
        {
            for (int i = from; i < section.Facts.Count; i++)
            {
                switch (section.Facts[i])
                {
                    case HitFact hit:
                        if (hit.Result == HitResult.ShieldBroke) yield return _strings.Get("hit.shield-broken");
                        else if (hit.Result == HitResult.Blocked) yield return _strings.Get("hit.blocked");
                        else if (hit.Damage.HasValue)
                            yield return i > 0 && section.StartsWithHit && hit.ByActor
                                ? _strings.Get("hit.then", hit.Damage.Value)
                                : _strings.Get(hit.Who.IsPlayer ? "hit.takes-you" : "hit.takes", hit.Damage.Value);
                        yield return Left(section, i);
                        foreach (var after in AfterHit(hit, several)) yield return after;
                        break;
                    case CollisionFact collision: yield return Collision(collision); break;
                    case MoveFact move:
                        yield return _strings.Get("move.to", move.To);
                        // A turn that follows says it.
                        if (move.FacingRight.HasValue && !section.Facts.Skip(i + 1).Any(f => f is TurnFact)) yield return Facing(move.FacingRight.Value);
                        break;
                    case TurnFact turn: yield return _strings.Get(turn.Right ? "turn.right" : "turn.left"); break;
                    case ReadyFact ready: yield return _strings.Get("tile.readies", ShortTile(ready.Tile)); break;
                    case HealthFact health:
                        yield return health.Delta > 0
                            ? _strings.Get("health.up", health.Delta)
                            : _strings.Get(health.Who.IsPlayer ? "hit.takes-you" : "hit.takes", -health.Delta);
                        yield return Left(section, i);
                        break;
                    case ChangeFact change:
                        yield return change.Change == Change.Died
                            ? Dies(change.Who, several)
                            : _strings.Get("change." + change.Change.ToString().ToLowerInvariant());
                        break;
                }
            }
        }

        /// <summary>"you take 2" and "you die" already say who.</summary>
        private static bool NamesYou(Section section)
        {
            if (!section.Who.IsPlayer) return false;
            switch (section.Facts[0])
            {
                case HitFact hit: return hit.Result == HitResult.Landed && (hit.Damage.HasValue || hit.Died && !hit.CurseSpent);
                case HealthFact health: return health.Delta < 0;
                case ChangeFact change: return change.Change == Change.Died;
                default: return false;
            }
        }

        private string Collision(CollisionFact c)
        {
            var parts = new List<string> { _strings.Get("collision.into", Name(c.Struck.Who)) };
            bool plain = c.Mover.Result == HitResult.Landed && c.Struck.Result == HitResult.Landed;
            if (plain && c.Mover.Damage.HasValue && c.Mover.Damage == c.Struck.Damage)
                parts.Add(_strings.Get("collision.each", c.Mover.Damage.Value));
            else
                foreach (var hit in new[] { c.Mover, c.Struck })
                    parts.Add(
                        hit.Result == HitResult.ShieldBroke ? Name(hit.Who) + " " + _strings.Get("hit.shield-broken")
                        : hit.Result == HitResult.Blocked ? Name(hit.Who) + " " + _strings.Get("hit.blocked")
                        : hit.Who.IsPlayer ? _strings.Get("hit.takes-you", hit.Damage ?? 0)
                        : Name(hit.Who) + " " + _strings.Get("hit.takes", hit.Damage ?? 0));
            if (c.Mover.Died && c.Struck.Died) parts.Add(_strings.Get("collision.both-die"));
            else
                foreach (var hit in new[] { c.Mover, c.Struck })
                    if (hit.Died) parts.Add((hit.Who.IsPlayer ? "" : Name(hit.Who) + " ") + Dies(hit.Who, false));
            foreach (var hit in new[] { c.Mover, c.Struck })
                if (hit.CurseSpent) parts.Add(Name(hit.Who) + " " + _strings.Get("hit.curse-spent"));
            foreach (var hit in new[] { c.Mover, c.Struck })
                if (hit.Left != null) parts.Add(_strings.Get("hit.left-you", hit.Left.Value));
            return Join(", ", parts);
        }

        private string Facing(bool right) => _strings.Get(right ? "fighter.facing-right" : "fighter.facing-left");

        private static bool Same(Fighter a, Fighter b) => a != null && b != null && Equals(a.Id, b.Id);

        private string Name(Fighter who)
        {
            if (who.IsPlayer) return _strings.Get("fighter.you");
            var name = _markup.Clean(who.Name);
            return who.Cell > 0 ? name + " " + who.Cell : name;
        }

        private string CellOrName(Fighter who) => who.IsPlayer || who.Cell == 0 ? Name(who) : who.Cell.ToString();

        // ---- lists ----

        private string Listed(IEnumerable<string> names)
        {
            var list = names.ToList();
            return list.Count < 2
                ? string.Concat(list)
                : _strings.Get("list.and", string.Join(", ", list.Take(list.Count - 1)), list[list.Count - 1]);
        }

        private string Numbers(IEnumerable<int> cells) => Listed(cells.Distinct().OrderBy(c => c).Select(c => c.ToString()));

        // ---- tiles ----

        private string Tile(TileState tile)
        {
            var parts = new List<string>
            {
                _markup.Clean(tile.Name) + (tile.Place > 0 ? " " + Order(tile.Place) : ""),
                tile.Damage.HasValue ? _strings.Get("tile.damage", tile.Damage.Value) : "",
                _strings.Get("tile.cooldown", tile.Cooldown),
                tile.TurnsLeft > 0 ? _strings.Get("tile.ready-in", tile.TurnsLeft) : "",
            };
            parts.AddRange(tile.Effects.Select(_markup.Clean));
            if (tile.ShowsLevel) parts.Add(_strings.Get("tile.level", tile.Level, tile.MaxLevel));
            return Join(". ", new[] { Join(", ", parts), _markup.Clean(tile.Refused) });
        }

        private string ShortTile(TileState tile) => string.Join(" ",
            new[] { _markup.Clean(tile.Name), tile.Damage?.ToString() }
                .Concat(tile.Effects.Select(_markup.Clean)).Where(p => !string.IsNullOrEmpty(p)));

        // ---- the board ----

        private string Cell(CellRead cell)
        {
            var parts = new List<string>();
            foreach (var fighter in cell.Fighters) parts.AddRange(Describe(fighter));
            if (cell.Marker != null) parts.Add(_markup.Clean(cell.Marker));
            if (cell.Warned) parts.Add(_strings.Get("cell.warned"));
            if (cell.Lit) parts.Add(_strings.Get("cell.lit"));
            if (cell.Trap) parts.Add(_strings.Get("cell.trap"));
            if (cell.Bomb) parts.Add(_strings.Get("cell.bomb"));
            if (cell.BombReady) parts.Add(_strings.Get("cell.bomb-ready"));
            if (cell.Coins > 0) parts.Add(Coins(cell.Coins));
            parts.AddRange(cell.Potions.Select(_markup.Clean));
            if (parts.Count == 0) parts.Add(_strings.Get("cell.empty"));
            return cell.Number + ", " + Join(", ", parts);
        }

        private IEnumerable<string> Describe(FighterState f)
        {
            yield return f.Who.IsPlayer ? _strings.Get("fighter.you") : _markup.Clean(f.Who.Name);
            foreach (var trait in f.Traits) yield return _markup.Clean(trait);
            if (f.Above) yield return _strings.Get("fighter.above");
            if (f.HealthPercent.HasValue) yield return Percent(f.HealthPercent);
            else if (f.MaxHealth > 0) yield return _strings.Get("fighter.health", f.Health, f.MaxHealth);
            yield return Facing(f.FacingRight);
            if (f.Armored) yield return _strings.Get("fighter.armored");
            if (f.Shield) yield return _strings.Get("change.shielded");
            if (f.Poisoned) yield return _strings.Get("change.poisoned");
            if (f.Cursed) yield return _strings.Get("change.cursed");
            yield return IntentWords(f);
            yield return Queue(f);
        }

        private string IntentWords(FighterState f)
        {
            var words = f.Frozen ? _strings.Get("change.frozen")
                : f.Intent == Intent.None ? "" : _strings.Get("intent." + f.Intent.ToString().ToLowerInvariant());
            return Join(", ", new[]
            {
                words,
                f.Order > 0 ? Order(f.Order) : "",
                f.Aimed.Count > 0 ? _strings.Get("intent.aimed", Numbers(f.Aimed)) : "",
            });
        }

        private string Order(int place)
        {
            var key = "order." + place;
            return _strings.Has(key) ? _strings.Get(key) : place.ToString();
        }

        private string Queue(FighterState f) =>
            string.Join(" " + _strings.Get("tile.then") + " ", f.Queue.Select(ShortTile));

        private string IntentLine(FighterState f, bool whole) => Join(", ", new[]
        {
            Name(f.Who) + (f.New && !whole ? " " + _strings.Get("fighter.new") : ""),
            IntentWords(f),
            whole || f.Attacks ? Queue(f) : "",
        });

        private void ComposeIntents(IntentsShown shown, List<Message> messages)
        {
            bool Tells(FighterState f) => shown.Mode == IntentMode.All || shown.Mode == IntentMode.Attacks && f.Attacks;
            // Someone who has just appeared is news even when their intent isn't wanted.
            var arrived = shown.Enemies.Where(f => f.New && !Tells(f)).Select(f => Name(f.Who)).ToList();
            if (arrived.Count > 0)
                Add(messages, Category.Wave, _strings.Get("fighter.arrived", Listed(arrived)), false);
            Add(messages, Category.Intent, Join(". ", shown.Enemies.Where(Tells).Select(f => IntentLine(f, false))), false);
        }

        // ---- readouts ----

        private string OutOf(string text) =>
            Fraction.Replace(_markup.Clean(text), m => _strings.Get("slider.value", m.Groups[1].Value, m.Groups[2].Value));

        private string Percent(int? value) => value.HasValue ? _strings.Get("fighter.percent", value.Value) : "";

        private string Coins(int count) => count == 1 ? _strings.Get("coin.one") : _strings.Get("coin.several", count);

        private string Pickups(PickupsChanged pickups)
        {
            var parts = new List<string>();
            foreach (var group in pickups.Items.GroupBy(i => pickups.Taken ? new KeyValuePair<string, int>(i.Key, 0) : i))
            {
                int count = group.Count();
                var name = group.Key.Key == null ? Coins(count) : _markup.Clean(group.Key.Key);
                if (group.Key.Key != null && count > 1) name = count + " " + name;
                parts.Add(pickups.Taken ? name : _strings.Get("marker.at", name, group.Key.Value));
            }
            return pickups.Taken ? _strings.Get("pickup.taken", Listed(parts)) : Join(", ", parts);
        }

        // ---- the tutorial ----

        private string Panel(PanelShown panel)
        {
            var lines = new List<string> { _markup.Clean(panel.Title) };
            foreach (var part in panel.Parts)
            {
                var line = part.QueueFirst != null
                    ? _strings.Get("tutorial.queue-picture", _markup.Clean(part.QueueFirst), _markup.Clean(part.QueueSecond))
                    : Join(": ", new[] { _markup.Clean(part.Text), part.Button == null ? "" : Button(part.Button) });
                // Several pictures carry a caption that repeats the title.
                if (line.Length > 0 && !lines.Exists(l => string.Equals(l, line, StringComparison.CurrentCultureIgnoreCase)))
                    lines.Add(line);
            }
            return Join(". ", lines);
        }
    }
}
