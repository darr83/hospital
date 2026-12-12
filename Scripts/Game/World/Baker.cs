using System;
using System.Collections.Generic;
using Godot;

namespace BlueprintHospital.Game.World;

/// <summary>
/// Renders drawing nodes into pictures off screen, a few at a time, so that detailed things which rarely
/// change (the built map, trees) are painted once and then shown as a single image.
/// </summary>
public partial class Baker : Node
{
    private sealed class Job
    {
        public object Key = null!;
        public Vector2I Size;
        public Transform2D View;
        public Func<Node2D[]> Build = null!;
        public Action<ImageTexture> Done = null!;
        public Func<float> Priority = null!;
        public SubViewport? Viewport;
        public int Frames;
        public bool Cancelled;
    }

    private const int AtOnce = 4;
    private readonly List<Job> _waiting = new();
    private readonly List<Job> _running = new();

    /// <summary>True while any picture is still being made.</summary>
    public bool Busy => _waiting.Count + _running.Count > 0;

    /// <summary>
    /// Asks for a picture. build makes the nodes to draw; view places the world on the picture; the lowest
    /// priority number is done first. A newer request with the same key replaces one still waiting.
    /// </summary>
    public void Request(object key, Vector2I size, Transform2D view, Func<Node2D[]> build, Action<ImageTexture> done, Func<float>? priority = null)
    {
        Cancel(key, runningToo: false);
        _waiting.Add(new Job { Key = key, Size = size, View = view, Build = build, Done = done, Priority = priority ?? (() => 0f) });
    }

    public void Cancel(object key, bool runningToo = true)
    {
        _waiting.RemoveAll(j => j.Key.Equals(key));
        if (!runningToo) return;
        foreach (var job in _running)
            if (job.Key.Equals(key)) job.Cancelled = true;
    }

    public override void _Process(double delta)
    {
        for (int i = _running.Count - 1; i >= 0; i--)
        {
            var job = _running[i];
            // The picture is drawn at the end of the frame it was set up in; one more frame makes sure of it.
            if (++job.Frames < 2) continue;
            _running.RemoveAt(i);
            if (!job.Cancelled)
            {
                var image = job.Viewport!.GetTexture().GetImage();
                if (image != null && !image.IsEmpty())
                {
                    image.GenerateMipmaps();
                    job.Done(ImageTexture.CreateFromImage(image));
                }
            }
            job.Viewport!.QueueFree();
        }

        while (_running.Count < AtOnce && _waiting.Count > 0)
        {
            // Only one picture per key is in the making at a time, so an older one can never land after a newer one.
            int best = -1;
            float bestScore = float.MaxValue;
            for (int i = 0; i < _waiting.Count; i++)
            {
                bool clash = false;
                foreach (var other in _running) clash |= other.Key.Equals(_waiting[i].Key);
                if (clash) continue;
                float score = _waiting[i].Priority();
                if (best < 0 || score < bestScore) { bestScore = score; best = i; }
            }
            if (best < 0) break;
            var job = _waiting[best];
            _waiting.RemoveAt(best);
            var viewport = new SubViewport
            {
                Size = job.Size, TransparentBg = true, Disable3D = true, GuiDisableInput = true,
                RenderTargetUpdateMode = SubViewport.UpdateMode.Always
            };
            AddChild(viewport);
            viewport.CanvasTransform = job.View;
            foreach (var node in job.Build()) viewport.AddChild(node);
            job.Viewport = viewport;
            _running.Add(job);
        }
    }
}
