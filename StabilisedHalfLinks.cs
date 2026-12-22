using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Reflection.Emit;
using AuroraPatch;
using HarmonyLib;

namespace StabilisedHalfLinksMod
{
    // AuroraPatch derives Patch.Name from GetType().Name and Patch.Folder from
    // <AuroraDir>\Patches\<Name>, so this class name must match the deploy folder.
    /// <summary>
    /// Galactic maps: a jump point link where exactly ONE end is stabilised (has a jump gate) is drawn half in the
    /// stabilised colour (orange by default) and half in the normal link colour. The orange half is the half that
    /// starts at the stabilised end, so you can see at a glance which side has the gate. A link with a gate on BOTH
    /// ends is still drawn entirely in the stabilised colour by Aurora itself, and a link with no gate is unchanged.
    ///
    /// Applies to both of Aurora's galactic maps: the 2D map and the 3D map ("Show Stabilised Links" checkbox on).
    ///
    /// How it works (Aurora C# 3.3.1; the 2.7.1 era names do not exist any more):
    ///   "Stabilised" is Aurora's own word for a jump gate: hk.f is the jump point's gate strength (FCT_JumpPoint
    ///   .JumpGateStrength) and hk.c is the same jump point seen from the other system. Aurora colours the whole
    ///   link with l4.gh ("GalMapStabilisedConnectionsColour", default orange 255,165,0) only when
    ///   hk.f &gt; 0 AND hk.c.f &gt; 0. Each map paints a link with ONE Graphics.DrawLine call; this patch swaps that
    ///   call for DrawConnection / DrawConnection3D below, which draw the link in two segments when exactly one end is
    ///   stabilised and otherwise just forward to the original DrawLine. Replacing the call (rather than drawing on top
    ///   afterwards) matters: the 2D map draws every link once from each end, so an overlay could be painted over by the
    ///   other end's pass, and the jump point buoy markers are drawn after the line and stay on top this way.
    ///
    ///   2D map:  lc.a(Graphics, Pen)            per-system paint of its links       (lc = galactic-map system node)
    ///   3D map:  bh.a(object, PaintEventArgs)   paint handler of the GalacticMap3D form (bh)
    /// </summary>
    public class StabilisedHalfLinks : AuroraPatch.Patch
    {
        public override string Description =>
            "Galactic map: a jump point link with a jump gate (stabilisation) at only one end is drawn half orange, " +
            "the half next to the stabilised end. Works on the 2D and the 3D galactic map.";

        public override IEnumerable<string> Dependencies => new List<string>();

        protected override void Loaded(Harmony harmony)
        {
            Half.Owner = this;

            MethodInfo map2d = Half.Find2DPainter();
            MethodInfo map3d = Half.Find3DPainter();

            bool ok2d = map2d != null && Half.Patch(harmony, this, map2d, nameof(Half.Transpiler2D), () => Half.Sites2D, "2D galactic map");
            bool ok3d = map3d != null && Half.Patch(harmony, this, map3d, nameof(Half.Transpiler3D), () => Half.Sites3D, "3D galactic map");

            if (map2d == null)
                LogError("[StabilisedHalfLinks] 2D galactic map NOT patched: lc.a(Graphics, Pen) was not found (or no longer looks like the link painter). Aurora.exe probably changed.");
            if (map3d == null)
                LogError("[StabilisedHalfLinks] 3D galactic map NOT patched: bh.a(object, PaintEventArgs) was not found (or no longer looks like the link painter). Aurora.exe probably changed.");

            if (!ok2d && !ok3d)
                throw new Exception("[StabilisedHalfLinks] Neither galactic map could be patched; nothing was changed.");

            LogInfo(string.Format("[StabilisedHalfLinks] Active. 2D galactic map: {0}. 3D galactic map: {1}.",
                ok2d ? "Enabled" : "DISABLED", ok3d ? "Enabled" : "DISABLED"));
        }
    }

    public static class Half
    {
        // ------------------------------------------------------------------ tuning knobs

        /// <summary>Colour of the stabilised half. null = use Aurora's own "stabilised connections" colour
        /// (Options > Galactic Map; default orange 255,165,0), so it follows your palette. Set a colour here
        /// (e.g. Color.Orange) to force one.</summary>
        public static Color? ColourOverride = null;

        /// <summary>The stabilised half is drawn at least this wide (Aurora draws fully stabilised links 3 wide).</summary>
        public static float MinimumWidth = 3f;

        internal static AuroraPatch.Patch Owner;
        private static bool _loggedError;

        // number of DrawLine calls swapped in the last transpile of each map
        internal static int Sites2D, Sites3D;

        private const BindingFlags AllDeclared = BindingFlags.Instance | BindingFlags.Static |
                                                 BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        /// <summary>bh (the 3D map form) is an internal class of Aurora.exe, so it is resolved by name; null if it is gone.</summary>
        private static readonly Type BhType = typeof(global::lc).Assembly.GetType("bh");

        // Reused for every segment: the maps repaint constantly while panning / zooming.
        private static Pen _segmentPen;

        // ------------------------------------------------------------------ drawing

        /// <summary>
        /// True if exactly one end of the link is stabilised and Aurora did not choose a special colour for it
        /// (military restricted links keep their restricted colour).
        /// </summary>
        internal static bool IsOneSided(Pen pen, global::hk link)
        {
            if (link == null || link.c == null) return false;
            if ((link.f > 0) == (link.c.f > 0)) return false;         // neither end, or both ends: vanilla handles it
            if (pen != null && pen.Color.ToArgb() == global::l4.gi.ToArgb()) return false; // military restricted
            return true;
        }

        private static Pen SegmentPen(float width)
        {
            if (_segmentPen == null) _segmentPen = new Pen(Color.Orange, width);
            _segmentPen.Color = ColourOverride.HasValue ? ColourOverride.Value : global::l4.gh;
            _segmentPen.Width = width < MinimumWidth ? MinimumWidth : width;
            return _segmentPen;
        }

        /// <summary>
        /// Replaces the DrawLine call of the 2D map: stack on entry was (Graphics, Pen, x1, y1, x2, y2), with (x1, y1) the
        /// system this link belongs to and (x2, y2) the system at the other end.
        /// </summary>
        public static void DrawConnection(Graphics g, Pen pen, float x1, float y1, float x2, float y2, global::hk link)
        {
            try
            {
                if (IsOneSided(pen, link))
                {
                    float mx = (x1 + x2) / 2f, my = (y1 + y2) / 2f;
                    Pen stabilised = SegmentPen(pen.Width);
                    if (link.f > 0)
                    {   // this end has the gate: orange next to it
                        g.DrawLine(stabilised, x1, y1, mx, my);
                        g.DrawLine(pen, mx, my, x2, y2);
                    }
                    else
                    {   // the far end has the gate
                        g.DrawLine(pen, x1, y1, mx, my);
                        g.DrawLine(stabilised, mx, my, x2, y2);
                    }
                    return;
                }
            }
            catch (Exception e)
            {
                LogOnce(e);
            }
            g.DrawLine(pen, x1, y1, x2, y2);
        }

        /// <summary>
        /// Replaces the DrawLine call of the 3D map: stack on entry was (Graphics, Pen, PointF from, PointF to). Aurora only
        /// draws stabilised links on this map when its "Show Stabilised Links" box is ticked (showStabilised), so the half
        /// colouring follows the same switch.
        /// </summary>
        public static void DrawConnection3D(Graphics g, Pen pen, PointF a, PointF b, global::hk link, bool showStabilised)
        {
            try
            {
                if (showStabilised && IsOneSided(pen, link))
                {
                    PointF mid = new PointF((a.X + b.X) / 2f, (a.Y + b.Y) / 2f);
                    Pen stabilised = SegmentPen(pen.Width);
                    if (link.f > 0)
                    {
                        g.DrawLine(stabilised, a, mid);
                        g.DrawLine(pen, mid, b);
                    }
                    else
                    {
                        g.DrawLine(pen, a, mid);
                        g.DrawLine(stabilised, mid, b);
                    }
                    return;
                }
            }
            catch (Exception e)
            {
                LogOnce(e);
            }
            g.DrawLine(pen, a, b);
        }

        private static void LogOnce(Exception e)
        {
            if (_loggedError || Owner == null) return;
            _loggedError = true;
            Owner.LogError("[StabilisedHalfLinks] Drawing a link failed (logged once; the link is drawn the normal way): " + e);
        }

        // ------------------------------------------------------------------ transpilers

        private static readonly MethodInfo DrawLine2D =
            typeof(Graphics).GetMethod("DrawLine", new[] { typeof(Pen), typeof(float), typeof(float), typeof(float), typeof(float) });
        private static readonly MethodInfo DrawLine3D =
            typeof(Graphics).GetMethod("DrawLine", new[] { typeof(Pen), typeof(PointF), typeof(PointF) });

        public static IEnumerable<CodeInstruction> Transpiler2D(IEnumerable<CodeInstruction> instructions)
        {
            int n;
            IEnumerable<CodeInstruction> r = Swap(instructions, DrawLine2D,
                AccessTools.Method(typeof(Half), nameof(DrawConnection)), false, out n);
            Sites2D = n;
            return r;
        }

        public static IEnumerable<CodeInstruction> Transpiler3D(IEnumerable<CodeInstruction> instructions)
        {
            int n;
            IEnumerable<CodeInstruction> r = Swap(instructions, DrawLine3D,
                AccessTools.Method(typeof(Half), nameof(DrawConnection3D)), true, out n);
            Sites3D = n;
            return r;
        }

        /// <summary>
        /// Swaps each call of <paramref name="drawLine"/> for <paramref name="replacement"/>, which takes the same arguments
        /// (the Graphics receiver becomes the first static argument) plus the current link (hk local) and, for the 3D map,
        /// the form's "show stabilised links" flag. The link local is whichever local receives the current item of the
        /// List&lt;hk&gt; enumerator.
        /// </summary>
        private static IEnumerable<CodeInstruction> Swap(IEnumerable<CodeInstruction> instructions, MethodInfo drawLine,
            MethodInfo replacement, bool passShowFlag, out int swapped)
        {
            List<CodeInstruction> code = new List<CodeInstruction>(instructions);
            MethodInfo getCurrent = AccessTools.Method(typeof(List<global::hk>.Enumerator), "get_Current");
            FieldInfo showFlag = passShowFlag && BhType != null ? AccessTools.Field(BhType, "o") : null;

            // The store of the List<hk> enumerator's current item is the "link" local.
            CodeInstruction linkLoad = null;
            for (int i = 0; i + 1 < code.Count && linkLoad == null; i++)
            {
                MethodInfo m = code[i].operand as MethodInfo;
                if (m != null && m == getCurrent) linkLoad = LoadMatchingStore(code[i + 1]);
            }

            swapped = 0;
            if (linkLoad == null || (passShowFlag && showFlag == null)) return code;

            List<CodeInstruction> result = new List<CodeInstruction>(code.Count + 8);
            foreach (CodeInstruction ins in code)
            {
                if ((ins.opcode == OpCodes.Callvirt || ins.opcode == OpCodes.Call) && ins.operand as MethodInfo == drawLine)
                {
                    // Keep branch targets / exception blocks that pointed at the DrawLine instruction.
                    CodeInstruction first = new CodeInstruction(linkLoad.opcode, linkLoad.operand);
                    first.labels.AddRange(ins.labels);
                    first.blocks.AddRange(ins.blocks);
                    result.Add(first);                                            // ..., link
                    if (passShowFlag)
                    {
                        result.Add(new CodeInstruction(OpCodes.Ldarg_0));           // ..., link, this
                        result.Add(new CodeInstruction(OpCodes.Ldfld, showFlag));   // ..., link, showStabilised
                    }
                    result.Add(new CodeInstruction(OpCodes.Call, replacement));
                    swapped++;
                }
                else
                {
                    result.Add(ins);
                }
            }
            return result;
        }

        private static CodeInstruction LoadMatchingStore(CodeInstruction store)
        {
            OpCode op = store.opcode;
            if (op == OpCodes.Stloc_0) return new CodeInstruction(OpCodes.Ldloc_0);
            if (op == OpCodes.Stloc_1) return new CodeInstruction(OpCodes.Ldloc_1);
            if (op == OpCodes.Stloc_2) return new CodeInstruction(OpCodes.Ldloc_2);
            if (op == OpCodes.Stloc_3) return new CodeInstruction(OpCodes.Ldloc_3);
            if (op == OpCodes.Stloc_S) return new CodeInstruction(OpCodes.Ldloc_S, store.operand);
            if (op == OpCodes.Stloc) return new CodeInstruction(OpCodes.Ldloc, store.operand);
            return null;
        }

        // ------------------------------------------------------------------ anchors (obfuscated names live here)

        /// <summary>Counts calls to <paramref name="target"/> in the method's ORIGINAL IL. The operand tokens belong to the
        /// method's own module (Aurora.exe), so each one is resolved there and compared as a method, not as a raw token
        /// (the token of System.Drawing's DrawLine differs between this assembly and Aurora's).</summary>
        internal static int CountCalls(MethodBase method, MethodInfo target)
        {
            if (method == null || target == null) return 0;
            MethodBody body = method.GetMethodBody();
            byte[] il = body == null ? null : body.GetILAsByteArray();
            if (il == null) return 0;
            int count = 0;
            for (int i = 0; i + 4 < il.Length; i++)
            {
                if (il[i] != 0x6F && il[i] != 0x28) continue; // callvirt / call
                int token = BitConverter.ToInt32(il, i + 1);
                if ((token >> 24) != 0x0A && (token >> 24) != 0x06) continue; // MemberRef / MethodDef tokens only
                try
                {
                    MethodBase resolved = method.Module.ResolveMethod(token, method.DeclaringType.GetGenericArguments(), null);
                    if (resolved != null && resolved == target) count++;
                }
                catch (Exception) { /* operand bytes of some other instruction */ }
            }
            return count;
        }

        internal static int CountStaticFieldLoads(MethodBase method, string fieldName)
        {
            FieldInfo f = typeof(global::l4).GetField(fieldName, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            MethodBody body = method == null ? null : method.GetMethodBody();
            byte[] il = body == null ? null : body.GetILAsByteArray();
            if (f == null || il == null) return 0;
            int token = f.MetadataToken, count = 0;
            for (int i = 0; i + 4 < il.Length; i++)
            {
                if (il[i] == 0x7E && BitConverter.ToInt32(il, i + 1) == token) count++; // ldsfld
            }
            return count;
        }

        /// <summary>lc.a(Graphics, Pen): the one lc method with that signature that draws links (one DrawLine, uses both link colours).</summary>
        internal static MethodInfo Find2DPainter()
        {
            MethodInfo found = null;
            foreach (MethodInfo m in typeof(global::lc).GetMethods(AllDeclared))
            {
                if (m.IsStatic || m.ReturnType != typeof(void)) continue;
                ParameterInfo[] ps = m.GetParameters();
                if (ps.Length != 2 || ps[0].ParameterType != typeof(Graphics) || ps[1].ParameterType != typeof(Pen)) continue;
                if (CountCalls(m, DrawLine2D) != 1) continue;
                if (CountStaticFieldLoads(m, "gh") < 1 || CountStaticFieldLoads(m, "gg") < 1) continue;
                if (found != null) return null; // ambiguous
                found = m;
            }
            return found;
        }

        /// <summary>bh.a(object, PaintEventArgs): the 3D map's paint handler (one PointF DrawLine, uses both link colours).</summary>
        internal static MethodInfo Find3DPainter()
        {
            if (BhType == null) return null;
            MethodInfo found = null;
            foreach (MethodInfo m in BhType.GetMethods(AllDeclared))
            {
                if (m.IsStatic || m.ReturnType != typeof(void)) continue;
                ParameterInfo[] ps = m.GetParameters();
                if (ps.Length != 2 || ps[0].ParameterType != typeof(object) ||
                    ps[1].ParameterType != typeof(System.Windows.Forms.PaintEventArgs)) continue;
                if (CountCalls(m, DrawLine3D) != 1) continue;
                if (CountStaticFieldLoads(m, "gh") < 1 || CountStaticFieldLoads(m, "gg") < 1) continue;
                if (found != null) return null; // ambiguous
                found = m;
            }
            // the form's "show stabilised links" flag must still be a bool field
            FieldInfo flag = AccessTools.Field(BhType, "o");
            return found != null && flag != null && flag.FieldType == typeof(bool) ? found : null;
        }

        /// <summary>Applies the transpiler; backs out (and says why) unless exactly one DrawLine call was swapped.</summary>
        internal static bool Patch(Harmony harmony, AuroraPatch.Patch log, MethodInfo target, string transpilerName,
                                   Func<int> sites, string label)
        {
            MethodInfo transpiler = AccessTools.Method(typeof(Half), transpilerName);
            harmony.Patch(target, null, null, new HarmonyMethod(transpiler), null);
            if (sites() == 1) return true;

            int found = sites();
            try { harmony.Unpatch(target, transpiler); } catch (Exception) { }
            log.LogError(string.Format("[StabilisedHalfLinks] {0} NOT patched: expected to replace 1 DrawLine call but replaced {1}.", label, found));
            return false;
        }
    }
}
