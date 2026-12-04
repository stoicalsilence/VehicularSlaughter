using UnityEngine;

[DisallowMultipleComponent]
public sealed class SupportBeamsVisual : MonoBehaviour
{
    private sealed class Jack
    {
        public WheelCollider wheel;
        public Transform mount, barrel, rod, foot, pin;
        public float radius;
    }

    private Jack[] jacks;
    private bool parked;
    private float extension;

    internal void Initialize(CarController car, Material dark, Material paint, Material steel)
    {
        if (jacks != null) return;
        var wheels = new[] { car.frontLeftCollider, car.frontRightCollider, car.rearLeftCollider, car.rearRightCollider };
        foreach (var wheel in wheels)
            if (wheel == null) return;

        var block = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        var cylinder = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
        jacks = new Jack[wheels.Length];
        for (int i = 0; i < wheels.Length; i++)
        {
            var wheel = wheels[i];
            Vector3 hub = WheelMount(wheel);
            Vector3 alongSill = WheelMount(wheels[(i + 2) % 4]) - hub;
            Vector3 outward = hub - WheelMount(wheels[i ^ 1]);
            outward.y = 0f;
            float r = transform.InverseTransformVector(wheel.transform.TransformVector(Vector3.up * wheel.radius)).magnitude;
            var mount = new GameObject("Support jack").transform;
            mount.SetParent(transform, false);
            mount.localPosition = hub + alongSill * .26f + outward.normalized * (.10f * r);
            mount.localRotation = Quaternion.LookRotation(outward.normalized, Vector3.up);
            // Keep the bracket as a unit-scale pivot for its moving parts.
            var bracket = Part(mount, "Sill plate", block, dark);
            bracket.localScale = new Vector3(.80f, .52f, .64f) * r;
            var jack = new Jack { wheel = wheel, mount = mount, radius = r,
                barrel = Part(mount, "Box section sleeve", block, paint),
                rod = Part(mount, "Sliding piston", cylinder, steel),
                foot = Part(mount, "Landing shoe", block, dark),
                pin = Part(mount, "Pivot pin", cylinder, steel) };
            jack.pin.localRotation = Quaternion.Euler(0, 0, 90);
            jack.pin.localScale = new Vector3(.28f, .48f, .28f) * r;
            jack.foot.localScale = new Vector3(.84f, .14f, .70f) * r;
            jacks[i] = jack;
            mount.gameObject.SetActive(false);
        }
    }

    private Vector3 WheelMount(WheelCollider wheel) =>
        transform.InverseTransformPoint(wheel.transform.TransformPoint(wheel.center));

    private static Transform Part(Transform parent, string name, Mesh mesh, Material material)
    {
        var part = new GameObject(name);
        part.transform.SetParent(parent, false);
        part.AddComponent<MeshFilter>().sharedMesh = mesh;
        part.AddComponent<MeshRenderer>().sharedMaterial = material;
        return part.transform;
    }

    internal void Deploy(bool active) => parked = active;

    internal void Stow()
    {
        parked = false;
        extension = 0f;
        if (jacks != null)
            foreach (var jack in jacks) jack.mount.gameObject.SetActive(false);
    }

    private void LateUpdate()
    {
        if (jacks == null || (!parked && extension <= 0f)) return;
        extension = Mathf.MoveTowards(extension, parked ? 1f : 0f, Time.deltaTime * 3f);
        float t = Mathf.SmoothStep(0f, 1f, extension);
        foreach (var jack in jacks)
        {
            var mount = jack.mount;
            float r = jack.radius;
            bool grounded = jack.wheel.GetGroundHit(out WheelHit ground);
            bool visible = extension > 0f && grounded && ground.collider != null;
            if (mount.gameObject.activeSelf != visible) mount.gameObject.SetActive(visible);
            if (!visible) continue;

            // Sample the surface under the shoe, beside the sill, using the wheel's ground collider.
            Vector3 origin = mount.TransformPoint(new Vector3(0f, 2f, 1.3f) * r);
            if (!ground.collider.Raycast(new Ray(origin, Vector3.down), out RaycastHit contact,
                    7f * mount.TransformVector(Vector3.up * r).magnitude))
            {
                mount.gameObject.SetActive(false);
                continue;
            }

            Vector3 normal = mount.InverseTransformDirection(contact.normal);
            Vector3 planted = mount.InverseTransformPoint(contact.point) + normal * (.07f * r);
            Vector3 end = Vector3.Lerp(new Vector3(0f, -.10f, .42f) * r, planted, t);
            Vector3 collar = end.normalized * Mathf.Min(.76f * r, end.magnitude * .76f);
            SetStrut(jack.barrel, Vector3.zero, collar, .43f * r, false);
            SetStrut(jack.rod, collar, end, .24f * r, true);
            jack.foot.localPosition = end;
            jack.foot.localRotation = Quaternion.FromToRotation(Vector3.up, normal);
        }
    }

    private static void SetStrut(Transform part, Vector3 a, Vector3 b, float width, bool cylindrical)
    {
        Vector3 span = b - a;
        part.localPosition = (a + b) * .5f;
        part.localRotation = Quaternion.FromToRotation(Vector3.up, span);
        part.localScale = new Vector3(width, span.magnitude * (cylindrical ? .5f : 1f), width);
    }

    private void OnDisable() => Stow();
}
