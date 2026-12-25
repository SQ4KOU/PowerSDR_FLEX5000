// PowerSDR FLEX-5000 P50: Shift+left-drag of existing console panels.
// Independent of the Thetis meter containers and the native RF/DSP/display paths.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace PowerSDR
{
    sealed unsafe public partial class Console
    {
        private sealed class P50MoveGroup
        {
            internal readonly string Name;
            internal readonly List<Control> Controls = new List<Control>();
            internal Point Offset;
            internal bool Custom;

            internal P50MoveGroup(string name, Point offset)
            {
                Name = name;
                Offset = offset;
            }
        }

        private sealed class P50MouseFilter : IMessageFilter
        {
            private readonly Console owner;
            internal P50MouseFilter(Console console) { owner = console; }
            public bool PreFilterMessage(ref Message m)
            {
                return owner.P50FilterMouse(m);
            }
        }

        private const int P50WmMouseMove = 0x0200;
        private const int P50WmLeftDown = 0x0201;
        private const int P50WmLeftUp = 0x0202;
        private const int P50WmLeftDoubleClick = 0x0203;
        private const string P50DatabaseTable = "SQ4KOU_WindowPositions_P50";

        private readonly Dictionary<Control, P50MoveGroup> p50PanelGroups =
            new Dictionary<Control, P50MoveGroup>();
        private readonly List<P50MoveGroup> p50Groups = new List<P50MoveGroup>();
        private readonly Dictionary<Control, Point> p50DragOrigins =
            new Dictionary<Control, Point>();

        private readonly Dictionary<Control, Point> p50UserLocations = new Dictionary<Control, Point>();

        private P50MouseFilter p50Filter;
        private P50MoveGroup p50ActiveGroup;
        private Control p50ActiveControl;
        private Point p50DragMouseStart;
        private Point p50DragApplied;
        private bool p50Applying;
        private Rectangle p56MainBounds, p56SetupBounds;
        private FormWindowState p56MainState;
        private readonly Dictionary<Control, Point> p57NativePrimary = new Dictionary<Control, Point>();
        private bool p57RecoveryPending;

        internal void P50InitWindowPositions()
        {
            if (p50Filter != null) return;

            Dictionary<string, Point> saved = P50ReadOffsets();
            P57MigrateDisplayGroups(saved);
            foreach (Control primary in new Control[] { grpVFOA, grpVFOB, grpMultimeter, grpRX2Meter })
                p57NativePrimary[primary] = primary.Location;

            // These are native, top-level WinForms panels, verified in
            // console.Designer.cs. Alternative band/mode panels move together.
            P50AddGroup("RX1_Meters", saved, grpMultimeter, pwrMstWatts, pwrMstSWR);
            P50AddGroup("RX2_Meter", saved, grpRX2Meter);
            P50AddGroup("RX1_Bands", saved, panelBandHF, panelBandGN, panelBandVHF);
            P50AddGroup("RX2_Bands", saved, panelBandHFRX2, panelBandGNRX2, panelBandVHFRX2);
            P50AddGroup("RX1_Mode", saved, panelMode);
            P50AddGroup("RX2_Mode", saved, panelRX2Mode);
            P50AddGroup("RX1_Filter", saved, panelFilter);
            P50AddGroup("RX2_Filter", saved, panelRX2Filter);
            P50AddGroup("VFO_A", saved, grpVFOA, VFODialA, VFODialAA);
            P50AddGroup("VFO_B", saved, grpVFOB, VFODialB, VFODialBB);
            P50AddGroup("VFO_Between", saved, grpVFOBetween);
            P50AddGroup("RX1_DSP", saved, panelDSP);
            P50AddGroup("RX2_DSP", saved, panelRX2DSP);
            P50AddGroup("Options", saved, panelOptions);
            P50AddGroup("Antenna", saved, panelAntenna);
            P50AddGroup("Sound", saved, panelSoundControls);
            P50AddGroup("Mode_Specific", saved,
                panelModeSpecificPhone, panelModeSpecificCW,
                panelModeSpecificFM, panelModeSpecificDigital);
            P50AddGroup("Date_Time", saved, panelDateTime);

            // P51 – remaining movable native control groups and the spectrum.
            // Distinct groups retain independent positions in the P50 table.
            // P57: each display selector has its own independent saved position.
            P50AddGroup("BandscopeWaterfall", saved, panelDisplay);
            P50AddGroup("RX1_Display", saved, panelDisplay2);
            P50AddGroup("RX2_Display", saved, panelRX2Display);
            P50AddGroup("VFO_Controls", saved, panelVFO);
            P50AddGroup("TS_Controls", saved, panelTS1);
            P50AddGroup("Radar", saved, panelTSRadar);
            P50AddGroup("DisplaySplit", saved, grpDisplaySplit);
            P50AddGroup("RX2_Mixer", saved, panelRX2Mixer);
            P50AddGroup("MultiRX", saved, panelMultiRX);
            P50AddGroup("Squelch", saved, chkSquelch, picSquelch, ptbSquelch);
            P50AddGroup("Power", saved, chkPower);
            P50AddGroup("RX2_Enable", saved, chkRX2);
            P50AddGroup("BCI", saved, chkBCI);
            P50AddGroup("IIC", saved, checkBoxIICPTT, checkBoxIICON);
            P50AddGroup("RX2_Squelch", saved, picRX2Squelch, ptbRX2Squelch);
            P50AddGroup("RX2_RF", saved, ptbRX2RF, lblRX2RF);
            P50AddGroup("RX2_BandOptions", saved,
                lblRX2Band, comboRX2Band, chkRX2Preamp, chkRX2Squelch);

            // Meters/Gadgets remains owned by its native P48 persistence.
            // Their native layout, spectrum drawing and P48 window state stay intact.
            foreach (P50MoveGroup group in p50Groups)
            {
                if (group.Offset == Point.Empty) continue;
                p50Applying = true;
                try
                {
                    foreach (Control panel in group.Controls)
                    {
                        panel.Anchor = AnchorStyles.Top | AnchorStyles.Left;
                        panel.Location = new Point(
                            panel.Left + group.Offset.X, panel.Top + group.Offset.Y);
                    }
                }
                finally { p50Applying = false; }
            }

            foreach (Control panel in p50PanelGroups.Keys)
                panel.LocationChanged += P50NativePanelLocationChanged;

            // Restore legacy offsets first, then resize, then restore exact P56 locations.
            P51InitBandscopeResize();
            p50Applying = true;
            try
            {
                foreach (P50MoveGroup group in p50Groups)
                {
                    group.Custom = group.Offset != Point.Empty;
                    foreach (Control panel in group.Controls)
                    {
                        Point actual;
                        if (saved.TryGetValue("Control." + panel.Name, out actual))
                        {
                            group.Custom = true;
                            panel.Anchor = AnchorStyles.Top | AnchorStyles.Left;
                            panel.Location = actual;
                        }
                    }
                    if (group.Custom) P50CaptureGroup(group);
                }
            }
            finally { p50Applying = false; }
            P57RecoverPrimaryPanels();
            P57CommitRecovery();
            p50Filter = new P50MouseFilter(this);
            Application.AddMessageFilter(p50Filter);
            P56BindStateGeometry();
            Disposed += delegate(object sender, EventArgs e)
            {
                if (p50Filter != null)
                {
                    Application.RemoveMessageFilter(p50Filter);
                    p50Filter = null;
                }
            };

            System.Diagnostics.Debug.WriteLine(
                "P50 window positions enabled: " + p50Groups.Count.ToString() +
                " groups; Shift+left-drag only.");
        }

        // The native console and Setup use the existing State keys rather
        // than Common.RestoreForm. Flush only these keys when movement ends.
        private void P56BindStateGeometry()
        {
            p56MainBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            p56MainState = WindowState;
            ResizeEnd += delegate { P56SaveStateGeometry(this, true); P57CommitRecovery(); };
            Resize += delegate
            {
                if (WindowState != p56MainState && WindowState != FormWindowState.Minimized)
                    P56SaveStateGeometry(this, true);
            };
            labelPowerSDR.MouseUp += delegate { P56SaveStateGeometry(this, true); };
            labelMove.MouseUp += delegate { P56SaveStateGeometry(this, true); };
            labelSize.MouseUp += delegate { P56SaveStateGeometry(this, true); P57CommitRecovery(); };
            labelMax.Click += delegate { P56SaveStateGeometry(this, true); P57CommitRecovery(); };
            if (setupForm != null)
            {
                Form setup = setupForm;
                p56SetupBounds = setup.Bounds;
                setup.ResizeEnd += delegate { P56SaveStateGeometry(setup, false); };
            }
        }

        private void P56SaveStateGeometry(Form form, bool main)
        {
            if (form == null || form.IsDisposed || form.Disposing || !form.Visible ||
                form.WindowState == FormWindowState.Minimized || DB.ds == null) return;
            Rectangle bounds = form.WindowState == FormWindowState.Normal ? form.Bounds : form.RestoreBounds;
            if (main ? bounds == p56MainBounds && form.WindowState == p56MainState : bounds.Location == p56SetupBounds.Location)
                return;
            string prefix = main ? "console_" : "setup_";
            ArrayList rows = new ArrayList {
                prefix + "top/" + bounds.Top.ToString(CultureInfo.InvariantCulture),
                prefix + "left/" + bounds.Left.ToString(CultureInfo.InvariantCulture)
            };
            if (main)
            {
                rows.Add("console_width/" + bounds.Width.ToString(CultureInfo.InvariantCulture));
                rows.Add("console_height/" + bounds.Height.ToString(CultureInfo.InvariantCulture));
                rows.Add("console_zaximize/" + (form.WindowState == FormWindowState.Maximized ? "Maximized" : "Normal"));
            }
            try
            {
                DB.MergeVarsAndWrite("State", rows);
                if (main) { p56MainBounds = bounds; p56MainState = form.WindowState; }
                else p56SetupBounds = bounds;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("State window geometry save failed: " + ex);
                MessageBox.Show(form, "Window geometry could not be saved:\n" + ex.Message,
                    "PowerSDR", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // Keep the old combined position for the first upgrade; exact per-control
        // P56 coordinates are still restored later, and new independent keys win.
        private static void P57MigrateDisplayGroups(Dictionary<string, Point> saved)
        {
            Point offset;
            if (!saved.TryGetValue("BandscopeWaterfall", out offset)) return;
            if (!saved.ContainsKey("RX1_Display")) saved["RX1_Display"] = offset;
            if (!saved.ContainsKey("RX2_Display")) saved["RX2_Display"] = offset;
        }

        // A primary frequency display or S-meter must never be stranded outside
        // the usable client area. Keep valid saved coordinates unchanged.
        private static Point P57RecoverLocation(Rectangle bounds, Rectangle area, Point nativeLocation)
        {
            Rectangle visible = Rectangle.Intersect(bounds, area);
            if (visible.Width >= Math.Min(48, bounds.Width) &&
                visible.Height >= Math.Min(24, bounds.Height)) return bounds.Location;
            Rectangle native = new Rectangle(nativeLocation, bounds.Size);
            if (area.Contains(native)) return nativeLocation;
            return new Point(
                Math.Max(area.Left, Math.Min(area.Right - Math.Min(bounds.Width, area.Width), bounds.Left)),
                Math.Max(area.Top, Math.Min(area.Bottom - Math.Min(bounds.Height, area.Height), bounds.Top)));
        }

        private void P57RecoverPrimaryPanels()
        {
            if (!Visible || WindowState == FormWindowState.Minimized || ClientSize.Width < 100 || ClientSize.Height < 100) return;
            Rectangle area = ClientRectangle;
            if (menuStrip1.Visible) area = Rectangle.FromLTRB(area.Left, Math.Max(area.Top, menuStrip1.Bottom), area.Right, area.Bottom);
            foreach (Control primary in new Control[] { grpVFOA, grpVFOB, grpMultimeter, grpRX2Meter })
            {
                P50MoveGroup group;
                Point nativeLocation;
                // The Legacy Items choices and model-specific RX2 visibility remain authoritative.
                if (primary == null || !primary.Visible || primary.Parent != this ||
                    !p50PanelGroups.TryGetValue(primary, out group) ||
                    !p57NativePrimary.TryGetValue(primary, out nativeLocation)) continue;

                Point target = P57RecoverLocation(primary.Bounds, area, nativeLocation);
                bool moved = target != primary.Location;
                if (moved)
                {
                    Point delta = new Point(target.X - primary.Left, target.Y - primary.Top);
                    bool previous = p50Applying;
                    p50Applying = true;
                    try
                    {
                        foreach (Control panel in group.Controls)
                        {
                            panel.Anchor = AnchorStyles.Top | AnchorStyles.Left;
                            panel.Location = new Point(panel.Left + delta.X, panel.Top + delta.Y);
                        }
                    }
                    finally { p50Applying = previous; }
                    group.Offset = new Point(group.Offset.X + delta.X, group.Offset.Y + delta.Y);
                    group.Custom = true;
                    P50CaptureGroup(group);
                    p57RecoveryPending = true;
                }

                // Preserve normal z-order except when an unrelated sibling
                // completely covers a primary control and makes it unreachable.
                bool obscured = false;
                int index = Controls.GetChildIndex(primary);
                for (int i = 0; i < index; i++)
                {
                    Control other = Controls[i];
                    if (other.Visible && !group.Controls.Contains(other) && other.Bounds.Contains(primary.Bounds))
                    { obscured = true; break; }
                }
                if (moved || obscured) primary.BringToFront();
            }
        }

        private void P57CommitRecovery()
        {
            if (!p57RecoveryPending || DB.ds == null) return;
            try { P50StoreOffsets(); p57RecoveryPending = false; }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Recovered panel geometry could not be saved: " + ex);
                MessageBox.Show(this, "Recovered panel geometry could not be saved:\n" + ex.Message,
                    "PowerSDR", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void P50AddGroup(
            string name, Dictionary<string, Point> saved, params Control[] members)
        {
            Point offset;
            if (!saved.TryGetValue(name, out offset)) offset = Point.Empty;
            P50MoveGroup group = new P50MoveGroup(name, offset);

            foreach (Control member in members)
            {
                // Never reposition docked controls or children of other panels.
                if (member == null || member.Parent != this ||
                    member.Dock != DockStyle.None)
                    continue;

                if (p50PanelGroups.ContainsKey(member))
                    throw new InvalidOperationException("P50 duplicate panel: " + member.Name);

                group.Controls.Add(member);
                p50PanelGroups.Add(member, group);
            }
            if (group.Controls.Count != 0) p50Groups.Add(group);
        }

        private Dictionary<string, Point> P50ReadOffsets()
        {
            Dictionary<string, Point> result = new Dictionary<string, Point>(
                StringComparer.Ordinal);
            ArrayList rows = DB.GetVars(P50DatabaseTable);
            if (rows == null) return result;

            foreach (object row in rows)
            {
                string s = row as string;
                if (String.IsNullOrEmpty(s)) continue;
                int slash = s.IndexOf('/');
                if (slash <= 0) continue;
                string[] xy = s.Substring(slash + 1).Split(',');
                if (xy.Length != 2) continue;

                int x, y;
                if (!Int32.TryParse(xy[0], NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out x) ||
                    !Int32.TryParse(xy[1], NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out y))
                    continue;

                // Prevent corrupt offsets from putting all panels off screen.
                if (Math.Abs((long)x) > 10000 || Math.Abs((long)y) > 10000)
                    continue;

                result[s.Substring(0, slash)] = new Point(x, y);
            }
            return result;
        }

        private void P50StoreOffsets()
        {
            ArrayList rows = new ArrayList();
            foreach (P50MoveGroup group in p50Groups)
            {
                rows.Add(group.Name + "/" +
                    group.Offset.X.ToString(CultureInfo.InvariantCulture) + "," +
                    group.Offset.Y.ToString(CultureInfo.InvariantCulture));
                if (group.Custom)
                    foreach (Control panel in group.Controls)
                        rows.Add("Control." + panel.Name + "/" + panel.Left.ToString(CultureInfo.InvariantCulture) + "," + panel.Top.ToString(CultureInfo.InvariantCulture));
            }
            DB.ReplaceVarsAndWrite(new Dictionary<string, ArrayList> {
                { P50DatabaseTable, rows }, { P51SizeTable, P51SizeRows() }
            });
        }

        private void P50CaptureGroup(P50MoveGroup group)
        {
            foreach (Control panel in group.Controls)
                p50UserLocations[panel] = panel.Location;
        }

        private void P50RestoreGroup(P50MoveGroup group)
        {
            bool previous = p50Applying;
            p50Applying = true;
            try
            {
                foreach (Control panel in group.Controls)
                {
                    Point position;
                    if (p50UserLocations.TryGetValue(panel, out position) && panel.Parent == this)
                        panel.Location = position;
                }
            }
            finally { p50Applying = previous; }
        }

        private void P50NativePanelLocationChanged(object sender, EventArgs e)
        {
            if (p50Applying || p50ActiveGroup != null || p51Resizing) return;
            Control panel = sender as Control;
            P50MoveGroup group;
            Point position;
            if (panel == null || !p50PanelGroups.TryGetValue(panel, out group) ||
                !group.Custom || panel.Parent != this ||
                !p50UserLocations.TryGetValue(panel, out position))
                return;

            // Native code may use either absolute assignments or relative moves.
            // Never add a stored delta again to an already adjusted position.
            bool previous = p50Applying;
            p50Applying = true;
            try { panel.Location = position; }
            finally { p50Applying = previous; }
        }

        private bool P50FilterMouse(Message message)
        {
            if (P51FilterBandscopeResize(message)) return true;
            if (p50ActiveGroup != null)
            {
                if (message.Msg == P50WmMouseMove)
                {
                    P50DragToMouse();
                    return true;
                }
                if (message.Msg == P50WmLeftUp)
                {
                    P50FinishDrag();
                    return true;
                }
                return false;
            }

            if (message.Msg != P50WmLeftDown &&
                message.Msg != P50WmLeftDoubleClick)
                return false;

            if ((Control.ModifierKeys & Keys.Shift) != Keys.Shift)
                return false;

            Control hit = Control.FromHandle(message.HWnd);
            if (hit == null) hit = Control.FromChildHandle(message.HWnd);
            while (hit != null)
            {
                P50MoveGroup group;
                if (p50PanelGroups.TryGetValue(hit, out group) && hit.Visible)
                {
                    p50ActiveGroup = group;
                    p50ActiveControl = hit;
                    p50DragMouseStart = Control.MousePosition;
                    p50DragApplied = Point.Empty;
                    p50DragOrigins.Clear();

                    foreach (Control panel in group.Controls)
                        p50DragOrigins.Add(panel, panel.Location);

                    // Capture keeps receiving mouse-up even beyond a panel edge.
                    Capture = true;
                    return true;
                }
                if (hit == this) break;
                hit = hit.Parent;
            }
            return false;
        }

        private void P50DragToMouse()
        {
            if (p50ActiveGroup == null || p50ActiveControl == null) return;

            Point cursor = Control.MousePosition;
            Point delta = new Point(
                cursor.X - p50DragMouseStart.X,
                cursor.Y - p50DragMouseStart.Y);
            Point original = p50DragOrigins[p50ActiveControl];

            // Keep a grab area inside the main form to avoid losing panels.
            int desiredX = original.X + delta.X;
            int desiredY = original.Y + delta.Y;
            int minX = 32 - p50ActiveControl.Width;
            int minY = 24 - p50ActiveControl.Height;
            int maxX = Math.Max(minX, ClientSize.Width - 32);
            int maxY = Math.Max(minY, ClientSize.Height - 24);
            desiredX = Math.Max(minX, Math.Min(maxX, desiredX));
            desiredY = Math.Max(minY, Math.Min(maxY, desiredY));
            delta = new Point(desiredX - original.X, desiredY - original.Y);

            if (delta == p50DragApplied) return;
            p50Applying = true;
            try
            {
                P57ApplyGroupDelta(p50ActiveGroup.Controls, p50DragOrigins, delta);
            }
            finally { p50Applying = false; }
            p50DragApplied = delta;
        }

        private static void P57ApplyGroupDelta(IEnumerable<Control> controls, Dictionary<Control, Point> origins, Point delta)
        {
            foreach (Control panel in controls)
            {
                panel.Anchor = AnchorStyles.Top | AnchorStyles.Left;
                Point start = origins[panel];
                panel.Location = new Point(start.X + delta.X, start.Y + delta.Y);
            }
        }

        private void P50FinishDrag()
        {
            P50MoveGroup moved = p50ActiveGroup;
            Point delta = p50DragApplied;
            p50ActiveGroup = null;
            p50ActiveControl = null;
            p50DragOrigins.Clear();
            Capture = false;

            if (moved == null || delta == Point.Empty) return;
            moved.Offset = new Point(
                moved.Offset.X + delta.X, moved.Offset.Y + delta.Y);
            moved.Custom = true;
            P50CaptureGroup(moved);
            try
            {
                P57RecoverPrimaryPanels();
                P50StoreOffsets();
                p57RecoveryPending = false;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("P50 position save failed: " + ex);
                MessageBox.Show(this,
                    "Window position could not be saved:\n" + ex.Message,
                    "PowerSDR P50", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
