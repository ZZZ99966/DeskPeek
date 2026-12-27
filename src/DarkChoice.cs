using System.Drawing;
using System.Windows.Forms;

sealed class DarkChoice : ComboBox
{
    public DarkChoice()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        ItemHeight = 23;
        FlatStyle = FlatStyle.Flat;
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        var g = e.Graphics;
        bool highlight = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
        using (var b = new SolidBrush(highlight ? Color.FromArgb(73, 50, 86) : BackColor))
            g.FillRectangle(b, e.Bounds);
        if (e.Index >= 0 && e.Index < Items.Count)
            Glass.Text(g, Items[e.Index].ToString(), Glass.text, Glass.bright, e.Bounds.X + 5, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height);
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg != 15 || !IsHandleCreated)
            return;
        using (var g = CreateGraphics())
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var brush = new SolidBrush(BackColor))
                g.FillRectangle(brush, Width - 22, 0, 22, Height);
            using (var pen = new Pen(Color.FromArgb(83, 69, 98)))
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            Glass.Line(g, Glass.mint, 1.4f, Width - 16, Height / 2 - 1, Width - 12, Height / 2 + 3);
            Glass.Line(g, Glass.mint, 1.4f, Width - 12, Height / 2 + 3, Width - 8, Height / 2 - 1);
        }
    }
}
