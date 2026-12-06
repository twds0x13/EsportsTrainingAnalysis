using System;
using System.Collections.Generic;
using UnityEngine;

namespace EsportsTraining.Client.Training.MovingTarget
{
    /// <summary>Simple first-person flat training area shared by moving and reaction targets.</summary>
    public sealed class AimTrainingArena : MonoBehaviour
    {
        private struct AimSample { public long Time; public Vector2 Position; public AimSample(long time, Vector2 position) { Time = time; Position = position; } }
        private readonly List<AimSample> _aimHistory = new List<AimSample>();
        private readonly System.Random _random = new System.Random();
        private Material _targetMaterial, _wallMaterial;
        private Transform _target;
        private float _yaw, _pitch, _width, _height, _distance, _radius, _centerX, _centerY;
        public Camera View { get; private set; }
        public bool TargetVisible { get; private set; }
        public Vector2 TargetPositionMeters { get; private set; }
        public bool IsAimOnTarget(Vector2 aim) { return TargetVisible && (aim - TargetPositionMeters).sqrMagnitude <= _radius * _radius; }

        public void Build(float width, float height, float radius, float distance = 10f, float fieldOfView = 70f, float centerX = 0f, float centerY = 0f)
        {
            _width = width; _height = height; _radius = radius; _distance = distance; _centerX = centerX; _centerY = centerY;
            var cameraObject = new GameObject("Training Camera", typeof(Camera));
            cameraObject.transform.SetParent(transform, false);
            View = cameraObject.GetComponent<Camera>(); View.clearFlags = CameraClearFlags.SolidColor;
            View.backgroundColor = new Color(.035f, .05f, .07f); View.cullingMask = 1 << 30; View.depth = 10; View.fieldOfView = fieldOfView;
            var shader = Resources.Load<Shader>("AimFlat");
            _wallMaterial = new Material(shader) { color = new Color(.09f, .12f, .16f) };
            _targetMaterial = new Material(shader) { color = new Color(.2f, .85f, .75f) };
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube); wall.name = "Training area"; wall.layer = 30; wall.transform.SetParent(transform, false);
            wall.transform.localPosition = new Vector3(centerX, centerY, distance + .1f); wall.transform.localScale = new Vector3(width, height, .1f); wall.GetComponent<Renderer>().sharedMaterial = _wallMaterial;
            var target = GameObject.CreatePrimitive(PrimitiveType.Cylinder); target.name = "Aim target"; target.layer = 30; target.transform.SetParent(transform, false); _target = target.transform;
            _target.localRotation = Quaternion.Euler(90, 0, 0); _target.localScale = new Vector3(radius * 2, .015f, radius * 2); target.GetComponent<Renderer>().sharedMaterial = _targetMaterial;
            HideTarget();
        }
        public void Look(Vector2 delta, float sensitivity)
        {
            _yaw = Mathf.Repeat(_yaw + delta.x * sensitivity + 180, 360) - 180;
            _pitch = Mathf.Clamp(_pitch - delta.y * sensitivity, -85, 85);
            View.transform.localRotation = Quaternion.Euler(_pitch, _yaw, 0);
        }
        public Vector2 AimPositionMeters()
        {
            var ray = View.ViewportPointToRay(new Vector3(.5f, .5f, 0)); var plane = new Plane(-transform.forward, new Vector3(_centerX, _centerY, _distance));
            float distance;
            if (!plane.Raycast(ray, out distance)) return new Vector2(_width * .5f, _height * .5f);
            var point = transform.InverseTransformPoint(ray.GetPoint(distance)); return new Vector2(point.x - _centerX + _width * .5f, point.y - _centerY + _height * .5f);
        }
        public void RecordAim(long elapsedMs)
        {
            var position = AimPositionMeters();
            if (_aimHistory.Count > 0 && _aimHistory[_aimHistory.Count - 1].Time == elapsedMs) _aimHistory[_aimHistory.Count - 1] = new AimSample(elapsedMs, position);
            else _aimHistory.Add(new AimSample(elapsedMs, position));
            if (_aimHistory.Count > 256) _aimHistory.RemoveRange(0, 128);
        }
        public Vector2 AimAt(long elapsedMs)
        {
            if (_aimHistory.Count == 0) return AimPositionMeters();
            if (elapsedMs <= _aimHistory[0].Time) return _aimHistory[0].Position;
            for (var i = 1; i < _aimHistory.Count; i++)
            {
                if (elapsedMs > _aimHistory[i].Time) continue;
                var a = _aimHistory[i - 1]; var b = _aimHistory[i]; var span = b.Time - a.Time;
                return span <= 0 ? b.Position : Vector2.Lerp(a.Position, b.Position, (elapsedMs - a.Time) / (float)span);
            }
            return _aimHistory[_aimHistory.Count - 1].Position;
        }
        public void PlaceTarget(Vector2 areaPosition)
        {
            if (_target == null) return; TargetPositionMeters = areaPosition; _target.localPosition = new Vector3(areaPosition.x - _width * .5f + _centerX, areaPosition.y - _height * .5f + _centerY, _distance); TargetVisible = true; _target.gameObject.SetActive(true);
        }
        public Vector2 RandomTargetPosition()
        {
            var xRange = Math.Max(0f, _width - 2 * _radius); var yRange = Math.Max(0f, _height - 2 * _radius);
            return new Vector2(_radius + (float)_random.NextDouble() * xRange, _radius + (float)_random.NextDouble() * yRange);
        }
        public void ShowRandomTarget() { PlaceTarget(RandomTargetPosition()); }
        public void HideTarget() { TargetVisible = false; if (_target != null) _target.gameObject.SetActive(false); }
        private void OnDestroy() { if (_targetMaterial != null) Destroy(_targetMaterial); if (_wallMaterial != null) Destroy(_wallMaterial); }
    }
}
