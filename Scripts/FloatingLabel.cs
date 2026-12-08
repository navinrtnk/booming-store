// Copyright (c) 2026 Navin Ratnayake (@navinrtnk). All rights reserved.
using Godot;

namespace BoomingStore;

/// <summary>Projects a world anchor onto the canvas after actor and camera updates.</summary>
public partial class FloatingLabel : Node3D
{
    private Label _label = null!;
    private Camera3D _camera = null!;

    public string Text
    {
        get => _label.Text;
        set
        {
            if (_label.Text == value) return;
            _label.Text = value;
            _label.Size = Vector2.Zero;
        }
    }

    public void SetTextColor(Color color) => _label.AddThemeColorOverride("font_color", color);

    public static FloatingLabel Create(Node3D parent, CanvasLayer layer, Camera3D camera,
        string name, string text, Vector3 offset, int fontSize = 14)
    {
        var anchor = new FloatingLabel { Name = name, Position = offset, ProcessPriority = 100, _camera = camera };
        var label = new Label { Text = text, MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", new("fff8ed"));
        label.AddThemeColorOverride("font_outline_color", new("151e31"));
        label.AddThemeConstantOverride("outline_size", 4);
        anchor._label = label;
        layer.AddChild(label);
        parent.AddChild(anchor);
        return anchor;
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree() || _label.Text.Length == 0)
        {
            _label.Hide();
            return;
        }
        var point = GlobalPosition;
        if (_camera.IsPositionBehind(point))
        {
            _label.Hide();
            return;
        }
        var projected = _camera.UnprojectPosition(point);
        var size = _label.Size;
        var position = (projected - new Vector2(size.X / 2, size.Y)).Round();
        if (_label.Position != position) _label.Position = position;
        _label.Show();
    }

    public override void _ExitTree()
    {
        if (IsInstanceValid(_label)) { _label.Hide(); _label.QueueFree(); }
    }
}
