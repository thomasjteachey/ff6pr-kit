using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Last.Data.User;
using ItemTableCommand = System.Func<string, object[], object>;

namespace PrKit.Ff6
{
    // Where the game keeps one of its hard-coded item tables.
    public enum ItemTableStorage { Missing = 0, Static = 1, Constant = 2, Instance = 3 }

    // Id: one static int. Array: a static int[]. Dict: one key of a static Dictionary<int, int[]>.
    public enum ItemTableKind { Id = 0, Array = 1, Dict = 2 }

    // The state of one table for its owner. The ints are shared by source-built copies of the kit.
    public static class ItemTableState
    {
        public const int Pending = 0, Remapped = 1, Unchanged = 2, Unexpected = 3, Reader = 4, Unsupported = 5,
                         Yielded = 6, Missing = 7, Failed = 8;

        public static string Name(int state) => state switch
        {
            Pending => "pending", Remapped => "remapped", Unchanged => "unchanged", Unexpected => "unexpected",
            Reader => "reader", Unsupported => "unsupported", Yielded => "yielded", Missing => "missing",
            Failed => "failed", _ => "state " + state,
        };
    }

    // An item as both its weapon or armor id and its content id. The game uses either space, table by table.
    public readonly record struct ItemRef(int ItemId, int ContentId, string Name = "");

    // One of the game's hard-coded item tables, the items the caller expects it to hold, and their replacement.
    public sealed record ItemTable(string TypeName, string Member, ItemTableKind Kind, int? Key,
                                   ItemRef[] Expected, ItemRef[] Replacement)
    {
        public string Name => TypeName.Split('.').Last() + "." + Member + (Key is int k ? $"[{k}]" : "");
    }

    // FF6 keys some item effects on ids in code. A static field the game reads at run time can be rewritten once;
    // a compile-time constant is inlined into its readers and is remapped by a hook there. Remap classifies the
    // table and does whichever applies. Callers keep their data; the kit owns the interop.
    public static class ItemTables
    {
        const string Key = "pr.ff6.item-tables.v1";
        const int FieldStatic = 0x10, FieldLiteral = 0x40;   // IL2CPP FIELD_ATTRIBUTE_*

        // How the game stores Type.Member: a writable static, an inlined constant, an instance field, or nothing.
        public static ItemTableStorage Classify(Type t, string member)
        {
            var ptrField = t?.GetField("NativeFieldInfoPtr_" + member, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
            if (ptrField == null) return ItemTableStorage.Missing;
            var info = (IntPtr)ptrField.GetValue(null);
            if (info == IntPtr.Zero) return ItemTableStorage.Missing;
            int flags = IL2CPP.il2cpp_field_get_flags(info);
            if ((flags & FieldLiteral) != 0) return ItemTableStorage.Constant;
            return (flags & FieldStatic) != 0 ? ItemTableStorage.Static : ItemTableStorage.Instance;
        }

        // Runs the game's static constructor for an interop type.
        public static void InitClass(Type t)
        {
            var store = typeof(Il2CppClassPointerStore<>).MakeGenericType(t);
            var field = store.GetField("NativeClassPtr", BindingFlags.Public | BindingFlags.Static);
            var ptr = (IntPtr)(field?.GetValue(null) ?? IntPtr.Zero);
            if (ptr == IntPtr.Zero)
            {
                System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(t.TypeHandle);
                ptr = (IntPtr)(field?.GetValue(null) ?? IntPtr.Zero);
            }
            if (ptr != IntPtr.Zero) IL2CPP.il2cpp_runtime_class_init(ptr);
        }

        // Claims a table for owner. The highest priority claim owns it; equal priorities keep registration order.
        // A static table is written when every positive native value is one of Expected (as item or content ids),
        // and its native contents return when the claim is released. A constant is remapped at a verified reader
        // when its native value is one of Expected. Otherwise the game's own table stays. Returns the state now;
        // Pending tables are retried by Update.
        public static int Remap(Harmony h, string owner, ItemTable table, int priority = 0)
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (table.Kind == ItemTableKind.Dict && table.Key == null) throw new ArgumentException("a Dict table needs a Key", nameof(table));
            if (!Game.Is(PrGame.FF6)) return ItemTableState.Unsupported;
            var r = Command("claim", new object[]
            {
                h, owner ?? "", priority, table.TypeName, table.Member, (int)table.Kind, table.Key,
                (table.Expected ?? System.Array.Empty<ItemRef>()).Select(i => i.ItemId).ToArray(),
                (table.Expected ?? System.Array.Empty<ItemRef>()).Select(i => i.ContentId).ToArray(),
                (table.Expected ?? System.Array.Empty<ItemRef>()).Select(i => i.Name ?? "").ToArray(),
                (table.Replacement ?? System.Array.Empty<ItemRef>()).Select(i => i.ItemId).ToArray(),
                (table.Replacement ?? System.Array.Empty<ItemRef>()).Select(i => i.ContentId).ToArray(),
                (table.Replacement ?? System.Array.Empty<ItemRef>()).Select(i => i.Name ?? "").ToArray(),
            });
            return r is int s ? s : ItemTableState.Failed;
        }

        // Drops owner's claim. The next claim takes over, or the native contents return.
        public static bool Release(string owner, ItemTable table) =>
            table != null && Game.Is(PrGame.FF6) && Command("release", new object[] { owner ?? "", table.TypeName, table.Member, table.Key }) is true;

        // Retries pending tables and rewrites a table whose class initialised late. Call every few seconds.
        public static int Update() => Game.Is(PrGame.FF6) && Command("update", System.Array.Empty<object>()) is int n ? n : 0;

        public static int State(string owner, ItemTable table) =>
            table != null && Command("state", new object[] { owner ?? "", table.TypeName, table.Member, table.Key }) is int s ? s : ItemTableState.Missing;

        // One line per claim: "<table> <owner> <state>: <detail>".
        public static string[] Report() => Command("report", System.Array.Empty<object>()) as string[] ?? System.Array.Empty<string>();

        static object Command(string op, object[] args)
        {
            var domain = AppDomain.CurrentDomain;
            ItemTableCommand command;
            lock (domain)
            {
                command = domain.GetData(Key) as ItemTableCommand;
                if (command == null)
                {
                    command = Engine.Command;
                    domain.SetData(Key, command);
                }
            }
            try { return command(op, args); }
            catch (Exception e) { Hooks.WarnOnce("item-tables." + op, e); return null; }
        }

        // The installed copy's state. Only the copy that first published the command delegate uses it.
        static class Engine
        {
            sealed class Claim
            {
                public string Owner;
                public int Priority, Order, State = ItemTableState.Pending;
                public int[] ExpItem, ExpContent, RepItem, RepContent;
                public string[] ExpNames, RepNames;
                public string Detail = "";
            }

            sealed class Table
            {
                public string TypeName, Member, Id;
                public int Kind;
                public int? DictKey;
                public readonly List<Claim> Claims = new List<Claim>();
                public int[] Native;          // the game's own contents, read before the first write
                public int[] Written;         // what the kit last wrote
                public string Space;          // "item" or "content"
                public ItemTableStorage Storage = ItemTableStorage.Missing;
                public bool Settled;
            }

            static readonly Dictionary<string, Table> tables = new Dictionary<string, Table>();
            static int order;
            static Harmony harmony;

            internal static object Command(string op, object[] a)
            {
                lock (tables)
                {
                    switch (op)
                    {
                        case "claim": return DoClaim(a);
                        case "release": return DoRelease((string)a[0], Id((string)a[1], (string)a[2], (int?)a[3]));
                        case "update":
                        {
                            int pending = 0;
                            foreach (var t in tables.Values) { Apply(t); if (!t.Settled) pending++; }
                            return pending;
                        }
                        case "state":
                        {
                            if (!tables.TryGetValue(Id((string)a[1], (string)a[2], (int?)a[3]), out var t)) return ItemTableState.Missing;
                            var c = t.Claims.FirstOrDefault(x => x.Owner == (string)a[0]);
                            return c?.State ?? ItemTableState.Missing;
                        }
                        case "report":
                            return tables.Values.SelectMany(t => t.Claims.Select(c =>
                                $"{t.Id} {c.Owner} {ItemTableState.Name(c.State)}: {c.Detail}")).ToArray();
                    }
                    return null;
                }
            }

            static string Id(string type, string member, int? key) => type.Split('.').Last() + "." + member + (key is int k ? $"[{k}]" : "");

            static object DoClaim(object[] a)
            {
                harmony ??= a[0] as Harmony;
                var c = new Claim
                {
                    Owner = (string)a[1], Priority = (int)a[2], Order = order++,
                    ExpItem = (int[])a[7], ExpContent = (int[])a[8], ExpNames = (string[])a[9],
                    RepItem = (int[])a[10], RepContent = (int[])a[11], RepNames = (string[])a[12],
                };
                string type = (string)a[3], member = (string)a[4];
                int? key = (int?)a[6];
                var id = Id(type, member, key);
                if (!tables.TryGetValue(id, out var t))
                    tables[id] = t = new Table { TypeName = type, Member = member, Kind = (int)a[5], DictKey = key, Id = id };
                t.Claims.RemoveAll(x => x.Owner == c.Owner);
                int at = t.Claims.FindIndex(x => x.Priority < c.Priority);
                t.Claims.Insert(at < 0 ? t.Claims.Count : at, c);
                t.Settled = false;
                Apply(t);
                return c.State;
            }

            static object DoRelease(string owner, string id)
            {
                if (!tables.TryGetValue(id, out var t) || t.Claims.RemoveAll(x => x.Owner == owner) == 0) return false;
                t.Settled = false;
                Apply(t);
                return true;
            }

            static Type FindType(string fullName)
            {
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    var t = asm.GetType(fullName, false);
                    if (t != null) return t;
                }
                return null;
            }

            static string Names(string[] names, int[] ids, int[] pick = null)
            {
                var all = Enumerable.Range(0, ids.Length).Where(i => pick == null || pick.Contains(ids[i])).Select(i => names[i]).ToArray();
                return all.Length == 0 ? "-" : string.Join(", ", all);
            }

            // The owner's state follows the table; later claims yield.
            static void Apply(Table t)
            {
                if (t.Settled) return;
                var owner = t.Claims.FirstOrDefault();
                foreach (var c in t.Claims.Skip(1))
                {
                    c.State = ItemTableState.Yielded;
                    c.Detail = $"owned by {owner.Owner} (priority {owner.Priority})";
                }
                try
                {
                    var type = FindType(t.TypeName);
                    var prop = type?.GetProperty(t.Member, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    t.Storage = type == null ? ItemTableStorage.Missing : Classify(type, t.Member);
                    if (prop == null || t.Storage == ItemTableStorage.Missing || t.Storage == ItemTableStorage.Instance)
                    {
                        Settle(t, owner, ItemTableState.Missing, t.Storage == ItemTableStorage.Instance ? "an instance field" : "not in the game");
                        return;
                    }
                    if (t.Storage == ItemTableStorage.Constant) { ApplyConstant(t, owner, prop); return; }
                    InitClass(type);
                    var cur = Read(t, prop);
                    if (cur == null) return;   // the class or its dictionary key is not ready: retry
                    if (t.Native == null || (t.Written != null && !cur.SequenceEqual(t.Written) && cur.SequenceEqual(t.Native)))
                    {
                        // first read, or the static constructor ran again and put the native contents back
                        if (t.Native == null) t.Native = cur;
                        t.Written = null;
                    }
                    else if (t.Written != null && !cur.SequenceEqual(t.Written))
                    {
                        Settle(t, owner, ItemTableState.Unexpected, $"changed outside the kit to [{string.Join(", ", cur)}]; left alone");
                        return;
                    }
                    if (owner == null)
                    {
                        if (t.Written != null) { Write(t, prop, t.Native); Kit.Info($"[kit] item table {t.Id}: native [{string.Join(", ", t.Native)}] restored"); }
                        t.Written = null;
                        t.Settled = true;
                        return;
                    }
                    var want = Want(t, owner, t.Native, out var why);
                    if (want == null)
                    {
                        if (t.Written != null) Write(t, prop, t.Native);
                        t.Written = null;
                        Settle(t, owner, why.StartsWith("empty") ? ItemTableState.Unchanged : ItemTableState.Unexpected, why);
                        return;
                    }
                    if (want.SequenceEqual(t.Native))
                    {
                        if (t.Written != null) Write(t, prop, t.Native);
                        t.Written = null;
                        Settle(t, owner, ItemTableState.Unchanged, $"already [{Names(owner.RepNames, owner.RepItem)}]");
                        return;
                    }
                    if (t.Written == null || !t.Written.SequenceEqual(want))
                    {
                        Write(t, prop, want);
                        t.Written = want;
                        Kit.Info($"[kit] item table {t.Id}: [{Names(owner.ExpNames, t.Space == "item" ? owner.ExpItem : owner.ExpContent, t.Native)}] -> " +
                                 $"[{Names(owner.RepNames, owner.RepItem)}] ({t.Space} ids [{string.Join(", ", t.Native)}] -> [{string.Join(", ", want)}], {owner.Owner})");
                    }
                    Settle(t, owner, ItemTableState.Remapped, $"{t.Space} ids [{string.Join(", ", t.Native)}] -> [{string.Join(", ", want)}]");
                }
                catch (Exception e)
                {
                    Settle(t, owner, ItemTableState.Failed, e.GetType().Name + ": " + e.Message);
                    Kit.Warn($"[kit] item table {t.Id}: {e.GetType().Name}: {e.Message}");
                }
            }

            static void Settle(Table t, Claim owner, int state, string detail)
            {
                t.Settled = true;
                if (owner == null) return;
                bool changed = owner.State != state || owner.Detail != detail;
                owner.State = state;
                owner.Detail = detail;
                if (changed && state != ItemTableState.Remapped)
                    Kit.Info($"[kit] item table {t.Id}: {ItemTableState.Name(state)} ({detail}, {owner.Owner})");
            }

            // The replacement in the id space the native values use, or null with the reason.
            static int[] Want(Table t, Claim c, int[] native, out string why)
            {
                var vals = native.Where(v => v > 0).ToArray();
                why = null;
                if (vals.Length == 0) { why = "empty in the game; nothing to remap"; return null; }
                if (vals.All(v => c.ExpItem.Contains(v))) t.Space = "item";
                else if (vals.All(v => c.ExpContent.Contains(v))) t.Space = "content";
                else
                {
                    why = $"holds [{string.Join(", ", native)}], not the expected [{Names(c.ExpNames, c.ExpItem)}]";
                    return null;
                }
                var want = t.Space == "item" ? c.RepItem : c.RepContent;
                if (t.Kind == (int)ItemTableKind.Id)
                {
                    if (want.Length > 1) Kit.Warn($"[kit] item table {t.Id}: one id, {want.Length} replacements; using {c.RepNames[0]}");
                    return new[] { want.Length > 0 ? want[0] : -1 };
                }
                return want.ToArray();
            }

            static int[] Read(Table t, PropertyInfo prop)
            {
                switch ((ItemTableKind)t.Kind)
                {
                    case ItemTableKind.Id: return new[] { (int)prop.GetValue(null) };
                    case ItemTableKind.Array: return (prop.GetValue(null) as Il2CppStructArray<int>)?.ToArray();
                    case ItemTableKind.Dict:
                    {
                        var dict = prop.GetValue(null) as Il2CppSystem.Collections.Generic.Dictionary<int, Il2CppStructArray<int>>;
                        int key = t.DictKey ?? 0;
                        return dict != null && dict.ContainsKey(key) ? dict[key].ToArray() : null;
                    }
                }
                return null;
            }

            static void Write(Table t, PropertyInfo prop, int[] values)
            {
                switch ((ItemTableKind)t.Kind)
                {
                    case ItemTableKind.Id: prop.SetValue(null, values[0]); break;
                    case ItemTableKind.Array: prop.SetValue(null, new Il2CppStructArray<int>(values)); break;
                    case ItemTableKind.Dict:
                        var dict = (Il2CppSystem.Collections.Generic.Dictionary<int, Il2CppStructArray<int>>)prop.GetValue(null);
                        dict[t.DictKey ?? 0] = new Il2CppStructArray<int>(values);
                        break;
                }
            }

            // --- constants: remapped at a verified reader -------------------------------------------------------

            static void ApplyConstant(Table t, Claim owner, PropertyInfo prop)
            {
                var reader = Readers.Find(t.TypeName, t.Member);
                if (owner == null) { reader?.Set(null); t.Settled = true; return; }
                int native;
                try { native = (int)prop.GetValue(null); }
                catch (Exception e) { reader?.Set(null); Settle(t, owner, ItemTableState.Failed, "constant unreadable: " + e.Message); return; }
                t.Native = new[] { native };
                var want = Want(t, owner, t.Native, out var why);
                if (want == null) { reader?.Set(null); Settle(t, owner, ItemTableState.Unexpected, "constant " + why); return; }
                bool same = (t.Space == "item" ? owner.ExpItem : owner.ExpContent).Where(v => v > 0).OrderBy(v => v)
                    .SequenceEqual((t.Space == "item" ? owner.RepItem : owner.RepContent).Where(v => v > 0).OrderBy(v => v));
                if (same) { reader?.Set(null); Settle(t, owner, ItemTableState.Unchanged, $"constant {native}, already [{Names(owner.RepNames, owner.RepItem)}]"); return; }
                if (reader == null)
                {
                    Settle(t, owner, ItemTableState.Unsupported, $"constant {native} inlined in its readers; no verified reader hook (the game's own check stays)");
                    return;
                }
                if (!reader.Install(harmony))
                {
                    Settle(t, owner, ItemTableState.Failed, $"constant {native}: reader hook {reader.Site} not installed (the game's own check stays)");
                    return;
                }
                reader.Set(owner.RepContent.Where(v => v > 0).ToArray());
                Settle(t, owner, ItemTableState.Reader, $"constant {native} at {reader.Site}: [{Names(owner.ExpNames, owner.ExpItem)}] -> [{Names(owner.RepNames, owner.RepItem)}]");
            }
        }

        // Reader hooks for FF6 constants, verified against the decompiled readers (tools/decomp/item_constants).
        // Each hook abstains (the game's own check runs) while no claim owns its constant.
        internal sealed class Readers
        {
            internal string TypeName, Member, Site;
            Func<Harmony, bool> install;
            bool? installed;
            internal int[] Content;   // replacement content ids while a claim owns the constant, else null

            internal bool Install(Harmony h)
            {
                if (installed.HasValue) return installed.Value;
                installed = h != null && install(h);
                return installed.Value;
            }

            internal void Set(int[] content) => Content = content;

            static readonly List<Readers> all = new List<Readers>();
            internal static Readers Find(string type, string member) => all.FirstOrDefault(r => r.TypeName == type && r.Member == member);

            static Readers Add(string type, string member, string site, Func<Harmony, bool> install)
            {
                var r = new Readers { TypeName = type, Member = member, Site = site, install = install };
                all.Add(r);
                return r;
            }

            // SerialBattleUtility.CanContiniusJumpAttack compares the armor id in both accessory slots with 120.
            internal static readonly Readers Horn = Add("Serial.FF6.Management.SerialBattleUtility", "ArmorIdHornOfDragon",
                "SerialBattleUtility.CanContiniusJumpAttack", h => new HookGroup(h, typeof(ReaderHooks), "FF6 item constant: Dragon Horn")
                    .Add(typeof(Serial.FF6.Management.SerialBattleUtility), "CanContiniusJumpAttack",
                         postfix: nameof(ReaderHooks.Horn_Postfix), priority: Priority.First).Apply().Success);

            // Tamanosuzu.CheckUseItem gates on SpcialFlagProvider.IsMoveHealing (the party wears content 328), then heals
            // each wearer that UseEquipmentTamanosuzu keeps by NaturalVitality / 4 through GiveHealToPartyCharacter.
            // IsMoveHealing and UseEquipmentTamanosuzu take the party by reference and cannot be patched, so the kit
            // runs the same steps with the replacement items in a prefix. Both constants name the same item.
            // One prefix serves both constants: a second copy would run the heal twice.
            static bool? tintinabarInstalled;
            static bool TintinabarHook(Harmony h) => tintinabarInstalled ??= new HookGroup(h, typeof(ReaderHooks), "FF6 item constant: Tintinabar")
                .Add(typeof(Last.Map.Tamanosuzu), "CheckUseItem", prefix: nameof(ReaderHooks.Tintinabar_Prefix)).Apply().Success;
            internal static readonly Readers Tintinabar = Add("Last.Map.Tamanosuzu", "HealingItemId", "Tamanosuzu.CheckUseItem", TintinabarHook);
            internal static readonly Readers TintinabarFlag = Add("Serial.FF6.Management.SpcialFlagData", "HealingItemId", "Tamanosuzu.CheckUseItem", TintinabarHook);

            internal static int[] TintinabarContent => Tintinabar.Content ?? TintinabarFlag.Content;
        }

        static bool Wears(OwnedCharacterData c, int[] content)
        {
            var equipment = c?.EquipmentData;
            if (equipment == null || content == null || content.Length == 0) return false;
            foreach (var it in equipment.Values)
                if (it != null && content.Contains(it.ContentId)) return true;
            return false;
        }

        static class ReaderHooks
        {
            // A remapped item may be another kind of armor, so every equipment slot counts.
            public static void Horn_Postfix(Last.Battle.BattleUnitData battleUnitData, ref bool __result)
            {
                var content = Readers.Horn.Content;
                if (content == null) return;
                try { __result = Wears(battleUnitData?.GetOwnedCharacterData(), content); }
                catch (Exception e) { Hooks.WarnOnce("item-tables.horn", e); }
            }

            public static bool Tintinabar_Prefix(Last.Map.Tamanosuzu __instance, Last.Map.IFootMonitorFunction footAccessor, ref bool __result)
            {
                var content = Readers.TintinabarContent;
                if (content == null || footAccessor == null || !Hooks.IsA<Last.Map.Tamanosuzu>(__instance)) return true;
                try
                {
                    __result = false;
                    var party = footAccessor.GetDuringTheMoveList();
                    if (party == null) return false;
                    var wearers = new List<OwnedCharacterData>();
                    foreach (var c in party)
                        if (c != null && Wears(c, content)) wearers.Add(c);
                    if (wearers.Count == 0) return false;
                    __result = true;
                    foreach (var c in wearers)
                    {
                        var who = c;
                        if (__instance.CheckCharacterInvalid(ref who)) continue;
                        var p = c.Parameter;
                        if (p == null) continue;
                        int heal = UnityEngine.Mathf.FloorToInt(p.NaturalVitality() * 0.25f);
                        __instance.GiveHealToPartyCharacter(footAccessor, c.Id, heal);
                    }
                    return false;
                }
                catch (Exception e) { Hooks.WarnOnce("item-tables.tintinabar", e); return true; }
            }
        }
    }
}
