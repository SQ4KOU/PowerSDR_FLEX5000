//=================================================================
// common.cs
//=================================================================
// PowerSDR is a C# implementation of a Software Defined Radio.
// Copyright (C) 2003-2013  FlexRadio Systems
//
// This program is free software; you can redistribute it and/or
// modify it under the terms of the GNU General Public License
// as published by the Free Software Foundation; either version 2
// of the License, or (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program; if not, write to the Free Software
// Foundation, Inc., 59 Temple Place - Suite 330, Boston, MA  02111-1307, USA.
//
// You may contact us via email at: gpl@flexradio.com.
// Paper mail may be sent to: 
//    FlexRadio Systems
//    4616 W. Howard Lane  Suite 1-150
//    Austin, TX 78728
//    USA
//=================================================================

using System;
using System.Collections;
using System.Diagnostics;
using System.Drawing;
using System.IO.Ports;
using System.Windows.Forms;

namespace PowerSDR
{
    public partial class Common
    {
        public static void ControlList(Control c, ref ArrayList a)
        {
            if (c.Controls.Count > 0)
            {
                foreach (Control c2 in c.Controls)
                    ControlList(c2, ref a);
            }

            if (c is CheckBox ||
                c is ComboBox ||
                c is NumericUpDown ||
                c is RadioButton ||
                c is TextBox ||
                c is TrackBar ||
                c is ColorButton)
                a.Add(c);
        }

        private static bool P49SerializeFormControl(Control c, ArrayList a)
        {
            if (c == null || String.IsNullOrEmpty(c.Name)) return false;

            ColorButton color = c as ColorButton;
            if (color != null)
            {
                Color clr=color.Color;
                a.Add(c.Name + "/" + clr.R + "." + clr.G + "." + clr.B + "." + clr.A);
                return true;
            }

            CheckBox check=c as CheckBox;
            if(check != null){ a.Add(c.Name + "/" + check.Checked.ToString()); return true; }

            ComboBox combo=c as ComboBox;
            if(combo != null){ a.Add(c.Name + "/" + combo.Text); return true; }

            NumericUpDown numeric=c as NumericUpDown;
            if(numeric != null){
                a.Add(c.Name + "/" + numeric.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return true;
            }

            RadioButton radio=c as RadioButton;
            if(radio != null){ a.Add(c.Name + "/" + radio.Checked.ToString()); return true; }

            TextBox text=c as TextBox;
            if(text != null){ a.Add(c.Name + "/" + text.Text); return true; }

            TrackBar track=c as TrackBar;
            if(track != null){
                a.Add(c.Name + "/" + track.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return true;
            }

            return false;
        }

        private static bool P49RestoreFormControl(Control c, string val)
        {
            if(c == null) return false;

            ColorButton color=c as ColorButton;
            if(color != null)
            {
                string[] parts=val.Split('.');
                int r,g,b,a;
                if(parts.Length==4 &&
                   Int32.TryParse(parts[0],out r) &&
                   Int32.TryParse(parts[1],out g) &&
                   Int32.TryParse(parts[2],out b) &&
                   Int32.TryParse(parts[3],out a))
                {
                    color.Color=Color.FromArgb(a,r,g,b);
                    return true;
                }
                return false;
            }

            CheckBox check=c as CheckBox;
            if(check != null){ bool v; if(Boolean.TryParse(val,out v)){ check.Checked=v; return true; } return false; }

            ComboBox combo=c as ComboBox;
            if(combo != null){ combo.Text=val; return true; }

            NumericUpDown numeric=c as NumericUpDown;
            if(numeric != null)
            {
                decimal v;
                if(!Decimal.TryParse(val,System.Globalization.NumberStyles.Number,System.Globalization.CultureInfo.InvariantCulture,out v) &&
                   !Decimal.TryParse(val,out v)) return false;
                if(v>numeric.Maximum)v=numeric.Maximum;
                if(v<numeric.Minimum)v=numeric.Minimum;
                numeric.Value=v;
                return true;
            }

            RadioButton radio=c as RadioButton;
            if(radio != null){ bool v; if(Boolean.TryParse(val,out v)){ radio.Checked=v; return true; } return false; }

            TextBox text=c as TextBox;
            if(text != null){ text.Text=val; return true; }

            TrackBar track=c as TrackBar;
            if(track != null)
            {
                int v;
                if(!Int32.TryParse(val,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out v) &&
                   !Int32.TryParse(val,out v)) return false;
                if(v>track.Maximum)v=track.Maximum;
                if(v<track.Minimum)v=track.Minimum;
                track.Value=v;
                return true;
            }

            return false;
        }
        public static void SaveForm(Form form, string tablename)
        {
            ArrayList a = BuildFormSnapshot(form);
            DB.ReplaceVars(tablename, ref a);
        }

        internal static ArrayList BuildFormSnapshot(Form form)
        {
            ArrayList a = new ArrayList();
            ArrayList temp = new ArrayList();
            ControlList(form, ref temp);

            foreach(Control c in temp)
                P49SerializeFormControl(c,a);

            AddFormGeometry(form, a);
            return a;
        }

        private static void AddFormGeometry(Form form, ArrayList a)
        {
            Rectangle bounds = form.WindowState == FormWindowState.Normal
                ? form.Bounds
                : form.RestoreBounds;

            a.Add("Top/" + bounds.Top.ToString(System.Globalization.CultureInfo.InvariantCulture));
            a.Add("Left/" + bounds.Left.ToString(System.Globalization.CultureInfo.InvariantCulture));
            a.Add("Width/" + bounds.Width.ToString(System.Globalization.CultureInfo.InvariantCulture));
            a.Add("Height/" + bounds.Height.ToString(System.Globalization.CultureInfo.InvariantCulture));
            a.Add("WindowState/" + (form.WindowState == FormWindowState.Maximized ? "Maximized" : "Normal"));

        }

        private sealed class GeometryBinding
        {
            internal string Table;
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Form, GeometryBinding> geometryBindings =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Form, GeometryBinding>();

        private static void BindFormGeometry(Form form, string tablename)
        {
            // Floating meters commit their geometry together with the container model.
            if (tablename.StartsWith("MeterDisplay_", StringComparison.Ordinal)) return;
            GeometryBinding binding;
            if (!geometryBindings.TryGetValue(form, out binding))
            {
                binding = new GeometryBinding();
                geometryBindings.Add(form, binding);
                form.ResizeEnd += delegate
                {
                    if (!form.Visible || form.IsDisposed || DB.ds == null) return;
                    try
                    {
                        ArrayList rows = DB.GetVars(binding.Table);
                        for (int i = rows.Count - 1; i >= 0; i--)
                        {
                            string row = rows[i] as string;
                            if (row != null && (row.StartsWith("Top/", StringComparison.Ordinal) ||
                                row.StartsWith("Left/", StringComparison.Ordinal) ||
                                row.StartsWith("Width/", StringComparison.Ordinal) ||
                                row.StartsWith("Height/", StringComparison.Ordinal) ||
                                row.StartsWith("WindowState/", StringComparison.Ordinal)))
                                rows.RemoveAt(i);
                        }
                        AddFormGeometry(form, rows);
                        DB.ReplaceVarsAndWrite(new System.Collections.Generic.Dictionary<string, ArrayList> { { binding.Table, rows } });
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine("Window geometry save failed: " + ex);
                        MessageBox.Show(form, "Window geometry could not be saved:\n" + ex.Message, "PowerSDR", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                };
            }
            binding.Table = tablename;
        }

        public static void RestoreForm(Form form, string tablename, bool restore_size)
        {
            ArrayList temp = new ArrayList();
            ControlList(form, ref temp);

            System.Collections.Generic.Dictionary<string,Control> controls =
                new System.Collections.Generic.Dictionary<string,Control>(StringComparer.Ordinal);

            foreach(Control c in temp)
            {
                if(c != null && !String.IsNullOrEmpty(c.Name))
                    controls[c.Name]=c;
            }

            ArrayList a=DB.GetVars(tablename);
            string windowState="Normal";
            int? top = null, left = null, width = null, height = null;

            foreach(string s in a)
            {
                if(String.IsNullOrEmpty(s)) continue;
                int slash=s.IndexOf('/');
                if(slash <= 0) continue;

                string name=s.Substring(0,slash);
                string val=s.Substring(slash+1);
                int n;

                if(name=="Top")
                {
                    if(Int32.TryParse(val,out n)) top=n;
                    continue;
                }
                if(name=="Left")
                {
                    if(Int32.TryParse(val,out n)) left=n;
                    continue;
                }
                if(name=="Width")
                {
                    if(restore_size && Int32.TryParse(val,out n) && n>0) width=n;
                    continue;
                }
                if(name=="Height")
                {
                    if(restore_size && Int32.TryParse(val,out n) && n>0) height=n;
                    continue;
                }
                if(name=="WindowState")
                {
                    windowState=val;
                    continue;
                }

                Control control;
                if(controls.TryGetValue(name,out control))
                {
                    if(!P49RestoreFormControl(control,val))
                        Debug.WriteLine("P49 form restore rejected value: " + tablename + "." + name + "=" + val);
                }
            }

            // Apply one complete rectangle, not four separate layout events.
            bool position = top.HasValue && left.HasValue;
            bool size = width.HasValue && height.HasValue;
            if (position) form.StartPosition = FormStartPosition.Manual;
            if (position || size)
                form.SetBounds(position ? left.Value : form.Left,
                    position ? top.Value : form.Top,
                    size ? width.Value : form.Width,
                    size ? height.Value : form.Height);
            ForceFormOnScreen(form);
            if(restore_size && String.Equals(windowState,"Maximized",StringComparison.OrdinalIgnoreCase))
                form.WindowState=FormWindowState.Maximized;
            BindFormGeometry(form, tablename);
        }

        public static void ForceFormOnScreen(Form f)
        {
            // Test real monitor work areas, not their bounding rectangle (which
            // can include empty space in an irregular multi-monitor arrangement).
            Rectangle bounds = f.Bounds;
            Rectangle grab = new Rectangle(bounds.Left, bounds.Top,
                Math.Max(1, bounds.Width), Math.Min(32, Math.Max(1, bounds.Height)));
            foreach (Screen screen in Screen.AllScreens)
            {
                Rectangle visible = Rectangle.Intersect(grab, screen.WorkingArea);
                if (visible.Width >= Math.Min(48, grab.Width) &&
                    visible.Height >= Math.Min(16, grab.Height)) return;
            }

            Rectangle area = Screen.FromRectangle(bounds).WorkingArea;
            int x = Math.Max(area.Left, Math.Min(area.Right - Math.Min(bounds.Width, area.Width), bounds.Left));
            int y = Math.Max(area.Top, Math.Min(area.Bottom - Math.Min(bounds.Height, area.Height), bounds.Top));
            f.Location = new Point(x, y);
        }

        public static void TabControlInsert(TabControl tc, TabPage tp, int index)
        {
            tc.SuspendLayout();
            // temp storage to rearrange tabs
            TabPage[] temp = new TabPage[tc.TabPages.Count + 1];

            // copy pages in order and insert new page when needed
            for (int i = 0; i < tc.TabPages.Count + 1; i++)
            {
                if (i < index) temp[i] = tc.TabPages[i];
                else if (i == index) temp[i] = tp;
                else if (i > index) temp[i] = tc.TabPages[i - 1];
            }

            // erase all tab pages
            while (tc.TabPages.Count > 0)
                tc.TabPages.RemoveAt(0);

            // add them back with new page inserted
            for (int i = 0; i < temp.Length; i++)
                tc.TabPages.Add(temp[i]);

            tc.ResumeLayout();
        }

        public static string[] SortedComPorts()
        {
            string[] ports = SerialPort.GetPortNames();
            Array.Sort<string>(ports, delegate (string strA, string strB)
            {
                try
                {
                    int idA = int.Parse(strA.Substring(3));
                    int idB = int.Parse(strB.Substring(3));

                    return idA.CompareTo(idB);
                }
                catch (Exception)
                {
                    return strA.CompareTo(strB);
                }
            });
            return ports;
        }

        public static string RevToString(uint rev)
        {
            return ((byte)(rev >> 24)).ToString() + "." +
                ((byte)(rev >> 16)).ToString() + "." +
                ((byte)(rev >> 8)).ToString() + "." +
                ((byte)(rev >> 0)).ToString();
        }
    }
}