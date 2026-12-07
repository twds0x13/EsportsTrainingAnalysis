using UnityEngine;

namespace EsportsTraining.Client.Training
{
    // Isolated world on layer 30. Hits use the exact circular face rather than a square UI hit area.
    public sealed class FixedTargetArena : MonoBehaviour
    {
        public Camera View { get; private set; }
        private FixedTargetParameters _parameters;
        private Transform _target;
        private float _yaw, _pitch;
        private Material _targetMaterial, _wallMaterial;
        public void Build(FixedTargetParameters parameters)
        {
            _parameters = parameters;
            var cameraObject = new GameObject("Training Camera", typeof(Camera));
            cameraObject.transform.SetParent(transform, false); View = cameraObject.GetComponent<Camera>();
            View.clearFlags = CameraClearFlags.SolidColor; View.backgroundColor = new Color(.035f, .05f, .07f);
            View.cullingMask = 1 << 30; View.depth = 10; View.fieldOfView = parameters.FieldOfViewDegrees;
            var shader = Resources.Load<Shader>("AimFlat");
            _wallMaterial = new Material(shader); _wallMaterial.color = new Color(.09f, .12f, .16f);
            _targetMaterial = new Material(shader); _targetMaterial.color = new Color(.2f, .85f, .75f);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube); wall.name = "Training wall";
            wall.transform.SetParent(transform, false); wall.layer = 30;
            wall.transform.localPosition = new Vector3(0, 0, parameters.DistanceMeters + .15f);
            wall.transform.localScale = new Vector3(60, 40, .1f); wall.GetComponent<Renderer>().sharedMaterial = _wallMaterial;
            var target = GameObject.CreatePrimitive(PrimitiveType.Cylinder); target.name = "Circular target";
            target.transform.SetParent(transform, false); target.layer = 30; _target = target.transform;
            _target.localRotation = Quaternion.Euler(90, 0, 0);
            _target.localScale = new Vector3(parameters.TargetDiameterMeters, .015f, parameters.TargetDiameterMeters);
            target.GetComponent<Renderer>().sharedMaterial = _targetMaterial;
            // Nine subtle position markers keep the grid readable while the aim stays in 3D space.
            for (var i = 0; i < 9; i++)
            {
                var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere); dot.name = "Grid position " + i;
                dot.layer = 30; dot.transform.SetParent(transform, false);
                dot.transform.localPosition = Position(i) + new Vector3(0, 0, .06f);
                dot.transform.localScale = Vector3.one * .06f; dot.GetComponent<Renderer>().sharedMaterial = _targetMaterial;
            }
            ShowTarget(4);
        }
        private Vector3 Position(int index)
        {
            return new Vector3(_parameters.CenterXMeters + (index % 3 - 1) * _parameters.AreaWidthMeters / 2,
            _parameters.CenterYMeters + (index / 3 - 1) * _parameters.AreaHeightMeters / 2, _parameters.DistanceMeters);
        }
        public void ShowTarget(int index) { _target.localPosition = Position(index); }
        public void Look(Vector2 delta, float sensitivity)
        {
            _yaw = Mathf.Repeat(_yaw + delta.x * sensitivity + 180, 360) - 180;
            _pitch = Mathf.Clamp(_pitch - delta.y * sensitivity, -85, 85);
            View.transform.localRotation = Quaternion.Euler(_pitch, _yaw, 0);
        }
        public bool IsAimOnTarget()
        {
            var ray = View.ViewportPointToRay(new Vector3(.5f, .5f, 0));
            var plane = new Plane(-transform.forward, _target.position);
            float distance;
            if (!plane.Raycast(ray, out distance)) return false;
            var hit = transform.InverseTransformPoint(ray.GetPoint(distance));
            var center = _target.localPosition;
            return new Vector2(hit.x - center.x, hit.y - center.y).sqrMagnitude <=
                _parameters.TargetDiameterMeters * _parameters.TargetDiameterMeters / 4;
        }
        private void OnDestroy()
        { if (_targetMaterial != null) Destroy(_targetMaterial); if (_wallMaterial != null) Destroy(_wallMaterial); }
    }
}
