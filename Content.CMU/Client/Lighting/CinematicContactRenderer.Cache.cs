using System.Numerics;
using Robust.Client.Graphics;
using Robust.Shared.Map;

namespace Content.Client.CMU14.Lighting;

internal sealed partial class CinematicContactRenderer
{
    internal int AtlasUpdates { get; private set; }
    internal int ProjectionBuilds { get; private set; }

    private readonly AtlasCell[] _cells;
    private readonly int[] _slots;
    private readonly Dictionary<EntityUid, int> _owners = new();
    private readonly ShaderInstance _erase;
    private IRenderTexture? _target;
    private MapId _map;
    private bool _reset;
    private ulong _geometry;
    private bool _geometryChanged;
    private readonly List<LightState> _previous = new(64);
    private readonly List<LightArea> _changed = new(128);

    // Only the layers actually drawn into the cell matter. A moving sprite can keep
    // its silhouette, but a new RSI frame, direction, equipment or scale changes it.
    private readonly record struct MaskLayer(Texture Texture, Matrix3x2 Transform, Box2 Rect, Vector4 Corners);
    private readonly record struct LightState(CinematicLightSource Source, int? Depth);
    private readonly record struct LightArea(Vector2 Position, float RadiusSquared);
    private readonly record struct ProjectionKey(Vector2 Origin, Vector2 Foot, float Width, float Height, float Reach, float Strength, Box2 SolidBounds);

    private sealed class AtlasCell(int lights)
    {
        public EntityUid Owner;
        public bool Claimed;
        public bool Dirty;
        public readonly SolidPart[] Parts = new SolidPart[8];
        public int PartCount;
        public readonly List<MaskLayer> Layers = new(4);
        public readonly Projection[] Light = new Projection[lights];
        public ProjectionKey Key;
        public int Count = -1;

        public void Release()
        {
            Owner = default;
            Layers.Clear();
            Count = -1;
            Claimed = Dirty = false;
        }
    }

    // Retain a slot by entity, independently of its distance rank. An abandoned
    // slot isn't sampled. It is erased before the next occupant writes to it.
    private void AssignCells()
    {
        foreach (var cell in _cells)
            cell.Claimed = false;
        for (var i = 0; i < _casters.Count; i++)
        {
            _slots[i] = -1;
            if (!_owners.TryGetValue(_casters[i].Uid, out var slot))
                continue;
            _slots[i] = slot;
            _cells[slot].Claimed = true;
        }

        foreach (var cell in _cells)
        {
            if (cell.Claimed || cell.Owner == default)
                continue;
            _owners.Remove(cell.Owner);
            cell.Release();
        }

        var next = 0;
        for (var i = 0; i < _casters.Count; i++)
        {
            if (_slots[i] >= 0)
                continue;
            while (_cells[next].Claimed)
                next++;
            var owner = _casters[i].Uid;
            _slots[i] = next;
            _cells[next].Owner = owner;
            _owners.Add(owner, next++);
        }
    }

    private void DrawAtlas()
    {
        var used = 0;
        for (var slot = 0; slot < _cells.Length; slot++)
        {
            var cell = _cells[slot];
            if (!cell.Dirty)
                continue;
            if (!_reset)
            {
                _frame.Handle.UseShader(_erase);
                _frame.Handle.SetTransform(Matrix3x2.Identity);
                _frame.Handle.DrawTextureRect(Texture.White,
                    Box2.CenteredAround(CellCenter(slot), new Vector2(Cell)), Color.White);
            }
            foreach (var layer in cell.Layers)
            {
                var shader = _masks.Get(used);
                if (_corners[used] == null)
                    shader.SetParameter("erase_cell", false);
                if (_corners[used] != layer.Corners)
                {
                    _corners[used] = layer.Corners;
                    shader.SetParameter("frame_corners", layer.Corners);
                }
                _frame.Handle.UseShader(shader);
                _frame.Handle.SetTransform(layer.Transform);
                _frame.Handle.DrawTextureRect(layer.Texture, layer.Rect, Color.White);
                used++;
            }
            cell.Dirty = false;
        }
    }

    // Projection.Source indexes the current frame. Include both the old and new
    // radius when a light moves, drops out or trades rank with another source.
    private void TrackLights()
    {
        _geometryChanged = _geometry != _occlusion.GeometryHash;
        _geometry = _occlusion.GeometryHash;
        _changed.Clear();
        var sources = _frame.Sources;
        for (var i = 0; i < sources.Count; i++)
        {
            var source = sources[i];
            var state = new LightState(source with { Score = 0f }, source.Sprite?.DrawDepth);
            if (i < _previous.Count)
            {
                if (_previous[i] == state)
                    continue;
                Invalidate(_previous[i].Source);
                _previous[i] = state;
            }
            else
                _previous.Add(state);
            Invalidate(source);
        }
        for (var i = _previous.Count - 1; i >= sources.Count; i--)
        {
            Invalidate(_previous[i].Source);
            _previous.RemoveAt(i);
        }
    }

    private void Invalidate(in CinematicLightSource source)
    {
        if (source.NativeEnergy > 0f && !source.Profile.ProceduralEmission)
            _changed.Add(new LightArea(source.Position, source.Radius * source.Radius));
    }

    private bool LightingChanged(Vector2 origin)
    {
        if (_geometryChanged)
            return true;
        foreach (var area in _changed)
        {
            if (Vector2.DistanceSquared(origin, area.Position) < area.RadiusSquared)
                return true;
        }
        return false;
    }

    private void Project(AtlasCell cell, in Caster caster, in Pose pose)
    {
        var key = new ProjectionKey(caster.Origin, pose.Foot, pose.Size.X, pose.PhysicalHeight, pose.GroundReach,
            pose.Strength, pose.SolidBounds);
        if (cell.Count >= 0 && cell.Key == key && !LightingChanged(caster.Origin))
        {
            for (var i = 0; i < cell.Count; i++)
                _projections.Add(cell.Light[i]);
            return;
        }

        ProjectionBuilds++;
        var start = _projections.Count;
        FindLights(caster, pose);
        cell.Key = key;
        cell.Count = _projections.Count - start;
        _projections.CopyTo(start, cell.Light, 0, cell.Count);
    }
}
