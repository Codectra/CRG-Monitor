using System.Text;

namespace CrgMonitor;

/// <summary>A DLGTEMPLATE in memory, for a small window without a resource file. Windows scales its units with the font and the display.</summary>
internal sealed class DialogTemplate
{
    public const uint Popup = 0x80000000, Child = 0x40000000, Visible = 0x10000000, Caption = 0xC00000, SystemMenu = 0x80000,
        TabStop = 0x10000, Border = 0x800000, DefaultButton = 1, ModalFrame = 0x80, SetFont = 0x40, AtMouse = 0x1000;
    public const ushort ButtonClass = 0x80, EditClass = 0x81, StaticClass = 0x82;

    private readonly MemoryStream _stream = new();
    private readonly BinaryWriter _writer;

    /// <param name="controls">How many controls will be added.</param>
    public DialogTemplate(uint style, int controls, short width, short height, string title)
    {
        _writer = new BinaryWriter(_stream, Encoding.Unicode);
        _writer.Write(style);
        _writer.Write(0u);
        foreach (short value in new short[] { (short)controls, 0, 0, width, height, 0, 0 }) _writer.Write(value); // place, no menu, standard class
        Text(title);
        _writer.Write((ushort)9);
        Text("Segoe UI");
    }

    public void Control(ushort kind, uint style, int id, int x, int y, int width, int height, string text)
    {
        while (_stream.Position % 4 != 0) _writer.Write((byte)0);
        _writer.Write(Child | Visible | style);
        _writer.Write(0u);
        foreach (int value in new[] { x, y, width, height, id, 0xFFFF, kind }) _writer.Write((ushort)value);
        Text(text);
        _writer.Write((ushort)0);
    }

    public byte[] ToArray()
    {
        _writer.Flush();
        return _stream.ToArray();
    }

    private void Text(string value)
    {
        _writer.Write(value.ToCharArray());
        _writer.Write((ushort)0);
    }
}
