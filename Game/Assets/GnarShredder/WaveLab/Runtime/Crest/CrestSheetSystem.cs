using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    [StructLayout(LayoutKind.Sequential)]
    public struct CrestVertex
    {
        public Vector3 Position;
        public Vector3 Velocity;
        public float Volume;
        public float Age;
        public float Active;
        public float RollerEnergy;
    }

    public readonly struct CrestFrontSample
    {
        public CrestFrontSample(
            Vector3 position,
            Vector3 surfaceVelocity,
            Vector2 breakerDirection,
            float depth,
            float frontSlope,
            float rollerEnergy,
            float volume = 0.015f)
        {
            Position = position;
            SurfaceVelocity = surfaceVelocity;
            BreakerDirection = breakerDirection.sqrMagnitude > 1e-8f
                ? new Vector2(breakerDirection.x, breakerDirection.y).normalized
                : Vector2.up;
            Depth = Mathf.Max(0.01f, depth);
            FrontSlope = frontSlope;
            RollerEnergy = Mathf.Max(0f, rollerEnergy);
            Volume = Mathf.Max(1e-5f, volume);
        }

        public Vector3 Position { get; }

        public Vector3 SurfaceVelocity { get; }

        public Vector2 BreakerDirection { get; }

        public float Depth { get; }

        public float FrontSlope { get; }

        public float RollerEnergy { get; }

        public float Volume { get; }
    }

    public sealed class CrestSheetSystem : IDisposable
    {
        public const int MaxVertices = 131072;
        public const float MaximumAge = 2.5f;
        public const float EmitSlope = 0.45f;
        private const float Gravity = 9.80665f;
        private const float Drag = 1.4f;

        private readonly CrestVertex[] _vertices;
        private readonly CrestVertex[] _activeScratch;
        private readonly Stack<int> _freeIndices;
        private readonly GraphicsBuffer _vertexBuffer;
        private readonly GraphicsBuffer _activeBuffer;
        private readonly GraphicsBuffer _drawArgs;
        private bool _disposed;

        public CrestSheetSystem()
        {
            _vertices = new CrestVertex[MaxVertices];
            _freeIndices = new Stack<int>(MaxVertices);
            for (var index = MaxVertices - 1; index >= 0; index--)
            {
                _freeIndices.Push(index);
            }

            _vertexBuffer = new GraphicsBuffer(
                GraphicsBuffer.Target.Structured,
                MaxVertices,
                Marshal.SizeOf<CrestVertex>());
            _vertexBuffer.name = "Crest Sheet Vertices";
            _activeScratch = new CrestVertex[MaxVertices];
            _activeBuffer = new GraphicsBuffer(
                GraphicsBuffer.Target.Structured,
                MaxVertices,
                Marshal.SizeOf<CrestVertex>());
            _activeBuffer.name = "Crest Sheet Active Vertices";
            _drawArgs = new GraphicsBuffer(
                GraphicsBuffer.Target.IndirectArguments,
                1,
                sizeof(uint) * 5);
            _drawArgs.name = "Crest Sheet Draw Args";
            Upload();
        }

        public GraphicsBuffer VertexBuffer => _vertexBuffer;

        /// <summary>Live particles compacted to the front of the buffer, refreshed each Step; renderers draw the first <see cref="ActiveVertexCount"/> entries.</summary>
        public GraphicsBuffer ActiveBuffer => _activeBuffer;

        public GraphicsBuffer DrawArgs => _drawArgs;

        public int ActiveVertexCount { get; private set; }

        public float AbsorbedVolume { get; private set; }

        public Vector3 AbsorbedMomentum { get; private set; }

        public int OrphanedVertexCount { get; private set; }

        public bool TryEmit(CrestFrontSample front)
        {
            ThrowIfDisposed();
            if (front.FrontSlope < EmitSlope || _freeIndices.Count == 0)
            {
                return false;
            }

            var index = _freeIndices.Pop();
            var speed = Mathf.Sqrt(Gravity * front.Depth);
            var direction = new Vector3(front.BreakerDirection.x, 0f, front.BreakerDirection.y);
            _vertices[index] = new CrestVertex
            {
                Position = front.Position,
                Velocity = front.SurfaceVelocity + direction * (0.6f * speed) + Vector3.up * (0.25f * speed),
                Volume = front.Volume,
                Age = 0f,
                Active = 1f,
                RollerEnergy = front.RollerEnergy
            };
            ActiveVertexCount++;
            return true;
        }

        public int Emit(IReadOnlyList<CrestFrontSample> fronts)
        {
            if (fronts == null)
            {
                throw new ArgumentNullException(nameof(fronts));
            }

            var emitted = 0;
            for (var index = 0; index < fronts.Count; index++)
            {
                emitted += TryEmit(fronts[index]) ? 1 : 0;
            }

            return emitted;
        }

        public void Step(float deltaTime, float baseHeight = 0f)
        {
            ThrowIfDisposed();
            if (deltaTime <= 0f || float.IsNaN(deltaTime) || float.IsInfinity(deltaTime))
            {
                throw new ArgumentOutOfRangeException(nameof(deltaTime));
            }

            var compactCount = 0;
            for (var index = 0; index < _vertices.Length; index++)
            {
                if (_vertices[index].Active < 0.5f)
                {
                    continue;
                }

                var vertex = _vertices[index];
                vertex.Age += deltaTime;
                vertex.Velocity += Vector3.down * (Gravity * deltaTime);
                vertex.Velocity *= Mathf.Exp(-Drag * deltaTime);
                vertex.Position += vertex.Velocity * deltaTime;

                if (vertex.Position.y <= baseHeight || vertex.Age >= MaximumAge)
                {
                    AbsorbedVolume += vertex.Volume;
                    AbsorbedMomentum += vertex.Velocity * vertex.Volume;
                    vertex.Position.y = baseHeight;
                    vertex.Active = 0f;
                    _freeIndices.Push(index);
                    ActiveVertexCount--;
                }
                else
                {
                    _activeScratch[compactCount++] = vertex;
                }

                _vertices[index] = vertex;
            }

            if (compactCount > 0)
            {
                _activeBuffer.SetData(_activeScratch, 0, 0, compactCount);
            }

            if (ActiveVertexCount < 0 || ActiveVertexCount > MaxVertices || _freeIndices.Count + ActiveVertexCount != MaxVertices)
            {
                OrphanedVertexCount++;
            }

            Upload();
        }

        public void Reset()
        {
            ThrowIfDisposed();
            Array.Clear(_vertices, 0, _vertices.Length);
            _freeIndices.Clear();
            for (var index = MaxVertices - 1; index >= 0; index--)
            {
                _freeIndices.Push(index);
            }

            ActiveVertexCount = 0;
            AbsorbedVolume = 0f;
            AbsorbedMomentum = Vector3.zero;
            OrphanedVertexCount = 0;
            Upload();
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _vertexBuffer.Dispose();
            _activeBuffer.Dispose();
            _drawArgs.Dispose();
        }

        private void Upload()
        {
            _vertexBuffer.SetData(_vertices);
            _drawArgs.SetData(new[] { (uint)ActiveVertexCount, 1u, 0u, 0u, 0u });
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(CrestSheetSystem));
            }
        }
    }
}
