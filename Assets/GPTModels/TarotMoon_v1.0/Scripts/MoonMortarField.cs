using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

// Snapshot per shell: no dependency on the firing structure remaining alive.
internal struct MoonMortarShot
{
    public Vector3 Start, Landing;
    public float Height, Flight, Warning, WarningOffset, WarningFill, Radius, VerticalReach;
    public Color WarningColor;
    public float PlayerDamage, VehicleDamage, HordeDamage, Knockback, StructureDamage, Edge;
    public Vector2 PlayerLaunch;
    public Vector3 VehicleLaunch;
    public bool Parked, Structures, Falloff;
    public LayerMask Layers;
    // Opt-in straight shots. Other artillery retains its existing ballistic path and splash.
    public int CoverLayers;
    public Vector3 ImpactNormal;
    public DestructibleEnemyStructure Owner;
    public GameObject Shell, Launch, Impact;
    public Material Marker;
    public float ShellScale, LaunchScale, ImpactScale, LaunchLifetime, ImpactLifetime, Tail;
    public bool Scorch;
    public float ScorchRadius, ScorchLifetime, ScorchFade, ScorchOpacity;
    public AudioClip LaunchAudio, IncomingAudio, ImpactAudio;
    public float LaunchVolume, IncomingVolume, ImpactVolume, LaunchRange, IncomingRange, ImpactRange, IncomingLead;
    // Opt-in boss rocket features. Default(struct) preserves all Moon shell behavior.
    public bool Powered, Interceptable;
    public float VerticalStart;
    public bool FixedAim;
    public ArmedRunBoss Pilot;
    public Vector3 SalvoOffset;
    // A deck lock stays on this point even if the player changes platforms.
    public Transform LandingPlatform;
    public Vector3 LocalLanding;
    public float InterceptHealth, InterceptRadius, InterceptFXScale;
    public int InterceptLayer;
    public GameObject InterceptFX;
    public AudioClip InterceptAudio;
}

/// <summary>One field per Moon runtime. No per-enemy updates, no shell rigidbodies or colliders.</summary>
internal sealed class MoonMortarField
{
    private sealed class Flight
    {
        public MoonMortarShot Shot;
        public GameObject Visual;
        public GroundDisc Warning;
        public AudioSource Whistle;
        public bool WhistleStarted;
        public BossRocketTarget Interceptor;
        public float Age;
        public Vector3 OriginalLanding;
        public float LastGuidance;
    }
    private sealed class Scorch
    {
        public GroundDisc Disc;
        public float Age, Lifetime, Fade;
        public Color Color;
    }
    private readonly HordeManager horde;
    private readonly PlayerHealth player;
    private readonly PlayerVehicleInteractor interactor;
    private readonly TerrainGenerator generator;
    private readonly Terrain terrain;
    private readonly GameObject root;
    private readonly int maxShells, maxScorches;
    private readonly List<Flight> flights = new List<Flight>(16);
    private readonly List<Scorch> scorches = new List<Scorch>(24);
    private readonly Collider[] overlap = new Collider[128];
    private readonly RaycastHit[] coverHits = new RaycastHit[32];
    private readonly Dictionary<HordeEnemy, EnemyHit> enemies = new Dictionary<HordeEnemy, EnemyHit>(128);
    private readonly Dictionary<DestructibleEnemyStructure, float> structures = new Dictionary<DestructibleEnemyStructure, float>();
    private bool disposed;
    private struct EnemyHit { public uint Generation; public float Fraction; }
    public bool HasCapacity => !disposed && root != null && flights.Count < maxShells;
    public MoonMortarField(HordeManager horde, PlayerHealth player, int maxShells, int maxScorches)
    {
        this.horde = horde; this.player = player; interactor = player.GetComponent<PlayerVehicleInteractor>();
        generator = horde.TarotTerrain; terrain = generator.terrain;
        this.maxShells = Mathf.Clamp(maxShells, 1, 128); this.maxScorches = Mathf.Clamp(maxScorches, 0, 128);
        root = new GameObject("Moon Artillery (runtime)");
    }
    private bool Running => !disposed && horde != null && horde.IsRunning && player != null && player.CurrentHealth > 0f;
    private float GroundHeight(Vector3 p) => terrain.SampleHeight(p) + terrain.transform.position.y;

    // Use the same nearest obstruction for the sight, moving shell and blast occlusion.
    public bool TraceCover(Vector3 from, Vector3 to, int layers, ArmedRunBoss pilot, out RaycastHit hit)
    {
        hit = default;
        Vector3 delta = to - from;
        float distance = delta.magnitude;
        if (layers == 0 || distance < .001f) return false;
        Vector3 direction = delta / distance;
        RaycastHit[] hits = coverHits;
        int count = Physics.RaycastNonAlloc(from, direction, hits, distance, layers, QueryTriggerInteraction.Ignore);
        if (count == hits.Length)
        {
            hits = Physics.RaycastAll(from, direction, distance, layers, QueryTriggerInteraction.Ignore);
            count = hits.Length;
        }
        float nearest = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            if (hits[i].distance >= nearest) continue;
            Collider c = hits[i].collider;
            if ((pilot && c.transform.IsChildOf(pilot.transform)) || c.GetComponentInParent<HordeEnemy>() ||
                c.GetComponentInParent<PlayerHealth>() || c.GetComponentInParent<CarController>()) continue;
            hit = hits[i];
            nearest = hit.distance;
        }
        return hit.collider != null;
    }

    public bool TryGround(Vector3 p, float padding, out Vector3 ground)
    {
        ground = p;
        if (terrain == null || terrain.terrainData == null || generator == null) return false;
        // Clamp scattered positions to the actual playable rectangle (including physical boundary inset).
        Vector3 o = terrain.transform.position, size = terrain.terrainData.size;
        float inset = generator.createBoundaryWalls ? Mathf.Clamp(generator.boundaryInset, 0f, Mathf.Min(size.x,size.z)*.25f) : 0f;
        inset += Mathf.Max(0f, padding);
        if (size.x <= inset * 2f || size.z <= inset * 2f) return false;
        p.x = Mathf.Clamp(p.x, o.x + inset, o.x + size.x - inset);
        p.z = Mathf.Clamp(p.z, o.z + inset, o.z + size.z - inset);
        if (!generator.IsInsidePlayableArea(p, padding)) return false;
        p.y = GroundHeight(p); ground = p; return true;
    }
    private Vector3 Position(MoonMortarShot s, float t)
    {
        // Authored parabola rather than gravity integration: always reaches the telegraphed landing point.
        if (!s.Powered) return Vector3.Lerp(s.Start, s.Landing, t) + Vector3.up * (4f * s.Height * t * (1f - t));
        // A powered rocket leaves nearly horizontally, then pitches down toward its marker.
        float travel = t;
        if (s.VerticalStart > 0f)
        {
            // Launch tubes eject vertically. Ease into horizontal guidance without a velocity jump.
            float u = Mathf.InverseLerp(s.VerticalStart, 1f, t);
            travel = u * u * (2f - u);
        }
        Vector3 p = Vector3.Lerp(s.Start, s.Landing, travel);
        p.y = Mathf.Lerp(s.Start.y, s.Landing.y, Mathf.Pow(t, 1.65f)) + 4f * s.Height * t * (1f - t);
        if (terrain != null) p.y = Mathf.Max(p.y, GroundHeight(p) + .55f * Mathf.Clamp01((1f-t)*12f));
        return p;
    }
    private Quaternion Rotation(MoonMortarShot s, float t)
    {
        Vector3 tangent = s.Powered ? Position(s, Mathf.Min(1f, t+.004f)) - Position(s, Mathf.Max(0f, t-.004f)) :
            s.Landing - s.Start + Vector3.up * (4f * s.Height * (1f - 2f * t));
        return tangent.sqrMagnitude > .0001f ? Quaternion.LookRotation(tangent) : Quaternion.identity;
    }
    public bool Launch(MoonMortarShot s)
    {
        if (!HasCapacity || !Running) return false;
        var f = new Flight { Shot = s, OriginalLanding = s.Landing };
        try
        {
            f.Visual = Object.Instantiate(s.Shell, s.Start, Rotation(s, 0f), root.transform);
            f.Visual.transform.localScale *= Mathf.Max(.01f,s.ShellScale);
            foreach (var col in f.Visual.GetComponentsInChildren<Collider>(true)) col.enabled = false;
            if (s.Interceptable)
            {
                var hitbox = new GameObject("Rocket interception hitbox");
                hitbox.layer = Mathf.Clamp(s.InterceptLayer,0,31);
                hitbox.transform.SetParent(f.Visual.transform,false);
                Vector3 scale = f.Visual.transform.lossyScale;
                hitbox.transform.localScale = new Vector3(1f/Mathf.Max(.001f,Mathf.Abs(scale.x)),1f/Mathf.Max(.001f,Mathf.Abs(scale.y)),1f/Mathf.Max(.001f,Mathf.Abs(scale.z)));
                var col = hitbox.AddComponent<SphereCollider>(); col.isTrigger = true; col.radius = Mathf.Max(.05f,s.InterceptRadius);
                f.Interceptor = hitbox.AddComponent<BossRocketTarget>();
                f.Interceptor.Bind(Mathf.Max(.1f,s.InterceptHealth), () => Intercept(f));
            }
            foreach (var ps in f.Visual.GetComponentsInChildren<ParticleSystem>(true)) ps.Play(false);
            if (s.IncomingAudio != null && s.IncomingLead > 0f)
            {
                f.Whistle = f.Visual.AddComponent<AudioSource>();
                f.Whistle.clip = s.IncomingAudio; f.Whistle.playOnAwake = false; f.Whistle.loop = true;
                f.Whistle.spatialBlend = 1f; f.Whistle.dopplerLevel = 0f; f.Whistle.rolloffMode = AudioRolloffMode.Linear;
                f.Whistle.minDistance = 3f; f.Whistle.maxDistance = Mathf.Max(4f,s.IncomingRange); f.Whistle.volume = Mathf.Clamp01(s.IncomingVolume);
                f.Visual.AddComponent<MoonMortarPauseAudio>().Bind(f.Whistle);
            }
            // Construct warning immediately, but only display it during the configured warning window.
            Vector3 impact = TraceCover(s.Start, s.Landing, s.CoverLayers, s.Pilot, out var cover)
                ? cover.point : s.Landing;
            f.Warning = new GroundDisc(root.transform, terrain, impact, s.Radius, s.WarningOffset,
                s.Marker, "Mortar impact warning", platform:s.LandingPlatform);
            f.Warning.Update(0f, s.WarningColor, s.WarningFill, false);
            f.Warning.SetVisible(s.Warning >= s.Flight - .001f);
            flights.Add(f);
            SpawnFX(s.Launch, s.Start, Rotation(s,0f), s.LaunchScale, s.LaunchLifetime);
            Play(s.LaunchAudio, s.Start, s.LaunchVolume, s.LaunchRange);
            return true;
        }
        catch { flights.Remove(f); RemoveFlight(f, false); throw; }
    }
    public void Tick(float dt)
    {
        if (!Running) return;
        for (int i = scorches.Count - 1; i >= 0; --i)
        {
            var s = scorches[i]; s.Age += dt;
            if (s.Age >= s.Lifetime) { s.Disc.Dispose(); scorches.RemoveAt(i); continue; }
            if (s.Lifetime - s.Age >= s.Fade) continue;
            float fade = s.Fade > 0f ? Mathf.Clamp01((s.Lifetime - s.Age) / s.Fade) : 1f;
            Color c = s.Color; c.a *= fade; s.Disc.Update(0f,c,0f,true);
        }
        // Remove the flight before any damage callback can synchronously end this run.
        for (int i = flights.Count - 1; i >= 0 && Running; --i)
        {
            var f = flights[i];
            float previousAge = f.Age;
            f.Age += dt;
            GuideRocket(f);
            var s = f.Shot;
            float t = Mathf.Clamp01(f.Age / s.Flight);
            float remaining = s.Flight - f.Age;
            if (s.CoverLayers != 0)
            {
                // Sweep from the PREVIOUS position to avoid tunnelling. Re-evaluate the
                // remaining line so moving or destroyed scenery can still change the hit.
                Vector3 from = Position(s, previousAge / s.Flight);
                if (TraceCover(from, s.Landing, s.CoverLayers, s.Pilot, out var cover))
                {
                    float speed = Vector3.Distance(s.Start, s.Landing) / s.Flight;
                    remaining = cover.distance / Mathf.Max(.001f, speed) - dt;
                    if (remaining <= 0f)
                    {
                        s.Landing = cover.point;
                        s.ImpactNormal = cover.normal;
                        s.Scorch = s.Scorch && cover.collider is TerrainCollider;
                        t = 1f;
                    }
                    else f.Warning.FollowImpact(cover.point);
                }
                else f.Warning.FollowImpact(s.Landing);
            }
            if (f.Visual != null) { f.Visual.transform.SetPositionAndRotation(Position(s,t),Rotation(s,t)); }
            if (remaining <= s.Warning)
            {
                f.Warning.SetVisible(true);
                bool locked = s.Pilot != null && !s.FixedAim && remaining <= s.Pilot.RocketLockTime;
                Color tint = locked ? Color.Lerp(s.WarningColor, new Color(1f,.88f,.47f,s.WarningColor.a), .7f) : s.WarningColor;
                f.Warning.Update(Mathf.Clamp01(1f - remaining / s.Warning), tint,locked ? Mathf.Max(.23f,s.WarningFill) : s.WarningFill,false);
            }
            if (!f.WhistleStarted && remaining <= s.IncomingLead && f.Whistle != null)
            { f.WhistleStarted = true; f.Whistle.Play(); }
            if (t < 1f) continue;
            flights.RemoveAt(i); RemoveFlight(f,true);
            SpawnFX(s.Impact,s.Landing + Vector3.up*.08f,Quaternion.identity,s.ImpactScale,s.ImpactLifetime);
            Play(s.ImpactAudio,s.Landing,s.ImpactVolume,s.ImpactRange);
            AddScorch(s);
            Damage(s);
        }
    }
    private void GuideRocket(Flight f)
    {
        if (f.Shot.LandingPlatform != null)
        {
            f.Shot.Landing = f.Shot.LandingPlatform.TransformPoint(f.Shot.LocalLanding);
            return;
        }
        ArmedRunBoss pilot = f.Shot.Pilot;
        float remaining = f.Shot.Flight - f.Age;
        float elapsed = f.Age - f.LastGuidance;
        if (pilot == null || f.Shot.FixedAim || f.Age < f.Shot.VerticalStart * f.Shot.Flight ||
            remaining <= pilot.RocketLockTime || elapsed < .08f) return;
        f.LastGuidance = f.Age;
        Vector3 wanted = pilot.RocketAim(remaining) + f.Shot.SalvoOffset;
        Vector3 offset = Vector3.ProjectOnPlane(wanted - f.OriginalLanding, Vector3.up);
        Vector3 bounded = f.OriginalLanding + Vector3.ClampMagnitude(offset, pilot.RocketCorrectionLimit);
        Vector3 next = Vector3.MoveTowards(f.Shot.Landing, new Vector3(bounded.x,f.Shot.Landing.y,bounded.z),
            pilot.RocketSteeringSpeed * Mathf.Min(elapsed,.16f));
        if ((next - f.Shot.Landing).sqrMagnitude < .0001f || !TryGround(next, 1f, out next)) return;
        f.Shot.Landing = next;
        f.Warning.MoveTo(next);
    }

    private void Intercept(Flight f)
    {
        // Remove first: a callback can never both intercept and land a rocket.
        if (disposed || !flights.Remove(f)) return;
        Vector3 p = f.Visual != null ? f.Visual.transform.position : f.Shot.Start;
        RemoveFlight(f,true);
        if (!Running) return;
        SpawnFX(f.Shot.InterceptFX,p,Quaternion.identity,Mathf.Max(.01f,f.Shot.InterceptFXScale),2f);
        Play(f.Shot.InterceptAudio,p,.85f,f.Shot.ImpactRange);
    }

    private void RemoveFlight(Flight f, bool tail)
    {
        if (f.Interceptor != null) f.Interceptor.Retire();
        if (f.Warning != null) f.Warning.Dispose();
        if (f.Whistle != null) f.Whistle.Stop();
        if (f.Visual == null) return;
        if (!tail || f.Shot.Tail <= 0f) { f.Visual.SetActive(false); Object.Destroy(f.Visual); return; }
        // World-space smoke is allowed to dissipate; the shell mesh disappears instantly.
        foreach (var r in f.Visual.GetComponentsInChildren<MeshRenderer>(true)) r.enabled = false;
        foreach (var ps in f.Visual.GetComponentsInChildren<ParticleSystem>(true)) ps.Stop(false,ParticleSystemStopBehavior.StopEmitting);
        foreach (var tr in f.Visual.GetComponentsInChildren<TrailRenderer>(true)) tr.emitting = false;
        Object.Destroy(f.Visual, f.Shot.Tail);
    }
    private void SpawnFX(GameObject prefab, Vector3 pos, Quaternion rot, float scale, float lifetime)
    {
        if (prefab == null || root == null || scale <= 0f) return;
        var go = Object.Instantiate(prefab,pos,rot,root.transform); go.transform.localScale *= scale;
        foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true)) ps.Play(false);
        Object.Destroy(go, Mathf.Max(.1f,lifetime));
    }
    private static void Play(AudioClip clip, Vector3 p, float volume, float range)
    { if (clip != null && volume > 0f) AudioManager.Play3D(clip,p,Mathf.Clamp01(volume),1,1,Mathf.Max(2f,range)); }
    private void AddScorch(MoonMortarShot shot)
    {
        if (!shot.Scorch || maxScorches == 0 || shot.ScorchOpacity <= 0f) return;
        while (scorches.Count >= maxScorches) { scorches[0].Disc.Dispose(); scorches.RemoveAt(0); }
        var sc = new Scorch
        {
            Disc = new GroundDisc(root.transform,terrain,shot.Landing,Mathf.Max(.1f,shot.ScorchRadius),Mathf.Max(.025f,shot.WarningOffset*.55f),shot.Marker,"Mortar scorch"),
            Lifetime = Mathf.Max(.1f,shot.ScorchLifetime), Fade = Mathf.Max(0f,shot.ScorchFade), Color = new Color(.075f,.061f,.05f,Mathf.Clamp01(shot.ScorchOpacity))
        };
        sc.Disc.Update(0f,sc.Color,0f,true); scorches.Add(sc);
    }
    private static Vector3 Closest(Collider c, Vector3 p)
    {
        // Collider.ClosestPoint is unsupported on concave meshes and wheel colliders.
        var mesh = c as MeshCollider;
        if (c is BoxCollider || c is SphereCollider || c is CapsuleCollider || (mesh != null && mesh.convex)) return c.ClosestPoint(p);
        return c.bounds.ClosestPoint(p);
    }
    private float HitFraction(Collider c, MoonMortarShot s)
    {
        Vector3 d = Closest(c,s.Landing + Vector3.up*.2f) - s.Landing;
        if (Mathf.Abs(d.y) > s.VerticalReach) return -1f;
        d.y = 0f; float dist = d.magnitude;
        if (dist > s.Radius) return -1f;
        if (s.CoverLayers != 0)
        {
            // Start just outside the struck face, so the very wall we hit can
            // shield a player standing immediately behind it from force and damage.
            Vector3 normal = s.ImpactNormal == Vector3.zero ? Vector3.up : s.ImpactNormal;
            // A structure can stop a shell without shielding itself from the resulting blast.
            if (TraceCover(s.Landing + normal * .06f, c.bounds.center, s.CoverLayers, s.Pilot, out var cover))
            {
                var target = c.GetComponentInParent<DestructibleEnemyStructure>();
                if (!target || cover.collider.GetComponentInParent<DestructibleEnemyStructure>() != target)
                    return -1f;
            }
        }
        return s.Falloff ? Mathf.Lerp(1f,Mathf.Clamp01(s.Edge),dist/s.Radius) : 1f;
    }
    private static Vector3 BlastDirection(Vector3 target, Vector3 landing)
    {
        Vector3 direction = target - landing;
        direction.y = 0f;
        return direction.sqrMagnitude > .0001f ? direction.normalized : Vector3.forward;
    }
    private static void LaunchVehicle(CarController car, MoonMortarShot shot, float fraction)
    {
        if (car == null || car.IsVehicleWrecked || fraction <= 0f) return;
        Vector3 direction = BlastDirection(car.transform.position, shot.Landing);
        float strength = Mathf.Clamp01(fraction);
        Vector3 velocity = (direction * shot.VehicleLaunch.x + Vector3.up * shot.VehicleLaunch.y) * strength;
        Vector3 roll = Vector3.Cross(Vector3.up, direction) * (shot.VehicleLaunch.z * strength);
        car.TryApplyChunkyLaunch(velocity, roll);
    }
    private void Damage(MoonMortarShot s)
    {
        if (!Running) return;
        enemies.Clear(); structures.Clear();
        CarController occupied = interactor != null && interactor.IsInVehicle ? interactor.currentCarController : null;
        CarController persistent = horde.TarotVehicle;
        float playerHit = -1f, carHit = -1f, parkedHit = -1f;
        Vector3 half = new Vector3(s.Radius,s.VerticalReach,s.Radius);
        int n = Physics.OverlapBoxNonAlloc(s.Landing,half,overlap,Quaternion.identity,s.Layers,QueryTriggerInteraction.Ignore);
        Collider[] hits = overlap;
        if (n == overlap.Length) { hits = Physics.OverlapBox(s.Landing,half,Quaternion.identity,s.Layers,QueryTriggerInteraction.Ignore); n = hits.Length; }
        for (int i = 0; i < n; ++i)
        {
            Collider c = hits[i]; if (c == null || c is TerrainCollider || c is WheelCollider) continue;
            var enemy = c.GetComponentInParent<HordeEnemy>();
            if (enemy != null)
            {
                if (s.HordeDamage <= 0f || enemy.IsDead || !enemy.isActiveAndEnabled) continue;
                float f = HitFraction(c,s); if (f < 0f) continue;
                if (!enemies.TryGetValue(enemy,out EnemyHit old) || f > old.Fraction) enemies[enemy] = new EnemyHit { Generation = enemy.SpawnGeneration, Fraction = f };
                continue;
            }
            // The player is parented to the occupied car. Identify the car FIRST.
            var car = c.GetComponentInParent<CarController>();
            if (car != null)
            {
                if (car.IsVehicleWrecked) continue;
                if (car == occupied) carHit = Mathf.Max(carHit,HitFraction(c,s));
                else if (s.Parked && car == persistent) parkedHit = Mathf.Max(parkedHit,HitFraction(c,s));
                continue;
            }
            if (occupied == null && c.GetComponentInParent<PlayerHealth>() == player)
            { playerHit = Mathf.Max(playerHit,HitFraction(c,s)); continue; }
            if (!s.Structures || s.StructureDamage <= 0f) continue;
            var structure = c.GetComponentInParent<DestructibleEnemyStructure>();
            if (structure == null || structure == s.Owner || !structure.IsTargetable ||
                (s.Pilot && structure.Boss == s.Pilot)) continue;
            float fraction = HitFraction(c,s); if (fraction < 0f) continue;
            if (!structures.TryGetValue(structure,out float prev) || fraction > prev) structures[structure] = fraction;
        }
        // Use the canonical environmental damage path: player cooldown, occupied-car routing and Tarot grace.
        // Never damage driver and car in the same shell. An unoccupied car is a separate optional recipient.
        if (occupied != null && carHit > 0f)
        {
            LaunchVehicle(occupied, s, carHit);
            if (s.Pilot != null) s.Pilot.DamageTarget(s.VehicleDamage * carHit);
            else if (s.VehicleDamage > 0f) player.TakeDamage(s.VehicleDamage * carHit);
        }
        else if (occupied == null && playerHit > 0f)
        {
            Vector3 direction = BlastDirection(player.transform.position, s.Landing);
            player.TryApplyChunkyLaunch((direction * s.PlayerLaunch.x + Vector3.up * s.PlayerLaunch.y) * Mathf.Clamp01(playerHit));
            if (s.Pilot != null) s.Pilot.DamageTarget(s.PlayerDamage * playerHit);
            else if (s.PlayerDamage > 0f) player.TakeDamage(s.PlayerDamage * playerHit);
        }
        if (!Running) return;
        if (parkedHit > 0f && persistent != null && persistent != occupied)
        {
            LaunchVehicle(persistent, s, parkedHit);
            if (s.VehicleDamage > 0f) persistent.TakeVehicleDamage(s.VehicleDamage * parkedHit);
        }
        // Capture pool generations before damage: enemy kills may cause nested item explosions and pool reuse.
        foreach (var pair in enemies)
        {
            if (!Running) return;
            if (pair.Key != null && pair.Key.isActiveAndEnabled && !pair.Key.IsDead && pair.Key.SpawnGeneration == pair.Value.Generation && pair.Value.Fraction > 0f)
                pair.Key.TakeDamage(s.HordeDamage * pair.Value.Fraction,s.Landing,Mathf.Max(0f,s.Knockback),0);
        }
        foreach (var pair in structures)
        {
            if (!Running) return;
            if (pair.Key != null && pair.Key.IsTargetable && pair.Value > 0f) pair.Key.TakeDamage(s.StructureDamage * pair.Value,s.Landing,0f,0);
        }
    }
    public void Dispose()
    {
        if (disposed) return; disposed = true;
        foreach (var f in flights) RemoveFlight(f,false);
        foreach (var s in scorches) s.Disc.Dispose();
        flights.Clear(); scorches.Clear();
        // Do not clear the hit dictionaries here: a synchronous death can call End inside their enumeration.
        if (root != null) { root.SetActive(false); Object.Destroy(root); }
    }

    // Terrain-conforming circle with radial UVs and a shared shader. No colliders or per-frame mesh rebuilding.
    internal sealed class GroundDisc
    {
        private readonly GameObject go;
        private readonly Mesh mesh;
        private readonly MeshRenderer renderer;
        private readonly Terrain terrain;
        private readonly Vector3[] vertices;
        private readonly Vector2[] uv;
        private readonly float radius, offset;
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        public GroundDisc(Transform parent, Terrain terrain, Vector3 p, float radius, float offset, Material material,
            string name, bool highContrast = false, Transform platform = null, bool detailed = false)
        {
            if (highContrast || platform) block.SetFloat("_HighContrast", 1f);
            go = new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));
            go.transform.SetParent(platform ? platform : parent,false);
            go.transform.position = p;
            renderer = go.GetComponent<MeshRenderer>(); renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; renderer.receiveShadows = false;
            // A large shockwave needs more samples than a small shell marker,
            // otherwise the expanding rim disappears under rolling terrain.
            int rings = detailed ? Mathf.Clamp(Mathf.CeilToInt(radius / 1.8f), 4, 28) : 4;
            int segments = Mathf.Max(40, rings * 5);
            this.terrain = terrain; this.radius = radius; this.offset = Mathf.Max(.01f,offset);
            vertices = new Vector3[1+segments*rings]; uv = new Vector2[vertices.Length];
            var triangles = new int[segments*3 + (rings-1)*segments*6]; int k = 0;
            Vector3 origin = terrain.transform.position, size = terrain.terrainData.size;
            vertices[0] = Vector3.up * (this.offset + (platform ? 0f : terrain.SampleHeight(p) + origin.y - p.y));
            uv[0] = Vector2.one*.5f;
            for (int r = 1; r <= rings; r++) for (int j = 0; j < segments; j++)
            {
                float a = j*Mathf.PI*2f/segments, frac = (float)r/rings;
                Vector2 v = new Vector2(Mathf.Cos(a),Mathf.Sin(a))*frac;
                int index = 1+(r-1)*segments+j;
                if (platform) vertices[index] = new Vector3(v.x*radius,this.offset,v.y*radius);
                else
                {
                    Vector3 world = p + new Vector3(v.x*radius,0f,v.y*radius);
                    world.x = Mathf.Clamp(world.x,origin.x,origin.x+size.x); world.z = Mathf.Clamp(world.z,origin.z,origin.z+size.z);
                    world.y = terrain.SampleHeight(world)+origin.y+this.offset;
                    vertices[index] = world-p;
                }
                uv[index] = (v+Vector2.one)*.5f;
                int next = 1+(r-1)*segments+(j+1)%segments;
                if (r == 1) { triangles[k++]=0; triangles[k++]=next; triangles[k++]=index; }
                else { int inner=index-segments, innerNext=next-segments; triangles[k++]=inner; triangles[k++]=innerNext; triangles[k++]=index; triangles[k++]=index; triangles[k++]=innerNext; triangles[k++]=next; }
            }
            mesh = new Mesh { name = name+" mesh", vertices=vertices, uv=uv, triangles=triangles }; mesh.RecalculateBounds();
            go.GetComponent<MeshFilter>().sharedMesh=mesh;
        }
        public void SetVisible(bool v) { if (renderer != null) renderer.enabled=v; }
        public void FollowImpact(Vector3 p)
        {
            // Keep the splash footprint on the ground even for a hit partway up a wall.
            if ((go.transform.position - p).sqrMagnitude > .01f) MoveTo(p);
        }
        public void MoveTo(Vector3 p)
        {
            go.transform.position = p;
            Vector3 origin = terrain.transform.position, size = terrain.terrainData.size;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector2 radial = (uv[i] * 2f - Vector2.one) * radius;
                Vector3 world = new Vector3(Mathf.Clamp(p.x + radial.x, origin.x, origin.x + size.x), p.y,
                    Mathf.Clamp(p.z + radial.y, origin.z, origin.z + size.z));
                world.y = terrain.SampleHeight(world) + origin.y + offset;
                vertices[i] = world - p;
            }
            mesh.vertices = vertices;
            mesh.RecalculateBounds();
        }
        public void Update(float progress, Color color, float fill, bool scorch, float core = 1f, float wave = -1f)
        {
            if (renderer == null) return;
            block.SetFloat("_Core", core);
            block.SetFloat("_Wave", wave);
            block.SetColor("_Tint",color); block.SetFloat("_Progress",progress); block.SetFloat("_Fill",fill); block.SetFloat("_Scorch",scorch?1f:0f);
            renderer.SetPropertyBlock(block);
        }
        public void Dispose() { if (go != null) { go.SetActive(false); Object.Destroy(go); } if (mesh != null) Object.Destroy(mesh); }
    }
}
