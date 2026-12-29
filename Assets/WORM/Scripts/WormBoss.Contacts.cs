using System.Collections.Generic;
using UnityEngine;

public sealed partial class WormBoss
{
    private Collider[] contacts = new Collider[96];
    private readonly HashSet<Component> crushed = new HashSet<Component>();
    private readonly HashSet<Component> waveHits = new HashSet<Component>();
    private Vector3 previousTip;
    private Collider[] chassis;
    private bool rammed;
    private DestructibleEnemyStructure ramPart;
    private Vector3 ramPoint, ramNormal;

    // Launch through the existing knockback path instead of letting an animated
    // kinematic collider bulldoze a driver or pin a walker beneath the ground.
    // Upper body surfaces remain rideable when approached from above.
    internal void FilterContact(Collider shell, Vector3 p, float radius, bool cutter, DestructibleEnemyStructure part)
    {
        if (walker && walker.enabled && (walker.transform.position - p).sqrMagnitude < 144)
        {
            bool ignore = cutter || phase == Phase.Fall || walker.bounds.min.y < p.y + radius * .4f;
            if (Physics.GetIgnoreCollision(shell, walker) != ignore)
                Physics.IgnoreCollision(shell, walker, ignore);
        }
        if (!vehicle || (vehicle.position - p).sqrMagnitude > 400) return;
        foreach (var c in chassis)
        {
            if (!c || !c.enabled || c.isTrigger || !c.gameObject.activeInHierarchy) continue;
            if (!Physics.GetIgnoreCollision(shell, c)) Physics.IgnoreCollision(shell, c);
            // These pairs never get collision callbacks. Test the actual posed shell without
            // allowing it to push the car, then resolve one contact after all links have moved.
            if ((ramPart && rammed) || c is WheelCollider || c.attachedRigidbody != vehicle ||
                !Physics.ComputePenetration(c, c.transform.position, c.transform.rotation,
                    shell, shell.transform.position, shell.transform.rotation, out var normal, out _)) continue;
            if (ramPart && Vector3.Dot(vehicle.velocity, normal - ramNormal) >= 0f) continue;
            ramPart = part;
            ramNormal = normal;
            ramPoint = shell.ClosestPoint(vehicle.worldCenterOfMass);
        }
    }

    private bool ClearSite(Vector3 p)
    {
        int count = Physics.OverlapSphereNonAlloc(p + Vector3.up * 2, 5, contacts,
            impactLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider c = contacts[i];
            if (c is TerrainCollider || c.transform.IsChildOf(transform) ||
                c.GetComponentInParent<SceneryImpact>() || c.GetComponentInParent<HordeEnemy>() ||
                c.GetComponentInParent<PlayerHealth>() || c.GetComponentInParent<CarController>()) continue;
            return false;
        }
        return true;
    }

    // Physics contact with the moving shell is deliberately filtered. Sweep the
    // descending cutter on every motion step so a fast plunge can't skip a car.
    private void DiveContact(Vector3 from, Vector3 to)
    {
        Vector3 travel = to - from;
        float sq = travel.sqrMagnitude;
        if (sq < .000001f) return;
        Vector3 nearest = from + travel * Mathf.Clamp01(Vector3.Dot(Centre - from, travel) / sq);
        float radius = links[0].radius + (Occupied ? 1.8f : .65f);
        if (!diveHit && age >= nextHit && (Centre - nearest).sqrMagnitude <= radius * radius)
        {
            diveHit = true;
            if (Occupied) diveHitParked = true;
            Launch(Direction(Centre - nearest, Direction(travel, heading)), diveDamage, diveLaunch);
        }
        if (defeated || aborted || diveHitParked || Occupied || !vehicle || age < nextParked) return;
        Vector3 car = vehicle.worldCenterOfMass;
        nearest = from + travel * Mathf.Clamp01(Vector3.Dot(car - from, travel) / sq);
        radius = links[0].radius + 1.8f;
        if ((car - nearest).sqrMagnitude > radius * radius) return;
        diveHitParked = true;
        nextParked = age + hitCooldown;
        Vector3 dir = Direction(car - nearest, heading);
        horde.TarotVehicle.TryApplyChunkyLaunch(dir * diveLaunch.x + Vector3.up * diveLaunch.y,
            Vector3.Cross(dir, Vector3.up) * 2.4f);
        horde.TarotVehicle.TakeVehicleDamage(diveDamage * damageScale);
    }

    private void TickContacts()
    {
        if (phase == Phase.Chase && age >= nextHit)
        {
            Vector3 nose = spine.Tip + heading * 3;
            Vector3 delta = Centre - nose;
            float radius = links[0].radius + (Occupied ? 1.8f : .65f);
            if (delta.sqrMagnitude < radius * radius || !Occupied && links[0].Riding(movement))
            {
                Vector3 side = Vector3.Cross(Vector3.up, heading);
                if (Vector3.Dot(side, delta) < 0) side = -side;
                Launch((side + heading * .36f).normalized, biteDamage, biteLaunch);
            }
            if (defeated || aborted) return;
            if (!Occupied && vehicle && age >= nextParked && (vehicle.position - nose).sqrMagnitude < 36)
            {
                nextParked = age + hitCooldown;
                horde.TarotVehicle.TryApplyChunkyLaunch(heading * biteLaunch.x + Vector3.up * biteLaunch.y, heading * 2);
                horde.TarotVehicle.TakeVehicleDamage(biteDamage * damageScale);
            }
        }
        if (age < nextCrush) return;
        nextCrush = age + .09f;
        crushed.Clear();
        Vector3 p = spine.Tip;
        if (previousTip == default || (previousTip - p).sqrMagnitude > 100) previousTip = p;
        if (p.y > Ground(p).y - 4)
            Sweep(previousTip, p, links[0].radius, crushDamage);
        previousTip = p;
        // Only query the section passing through the ground. A folded underground
        // tail shouldn't kill enemies or uproot trees above its tunnel.
        for (int i = 1; i < links.Length; i++)
        {
            var link = links[i];
            if (!link.Target) continue;
            Vector3 centre = link.transform.position;
            if (centre.y > Ground(centre).y + 6) continue;
            Sweep(centre, centre, link.radius, crushDamage);
            if (aborted || defeated) return;
        }
    }

    private void Sweep(Vector3 from, Vector3 to, float radius, float damage)
    {
        int count;
        while ((count = Physics.OverlapCapsuleNonAlloc(from, to, radius, contacts, impactLayers, QueryTriggerInteraction.Ignore)) == contacts.Length)
            System.Array.Resize(ref contacts, contacts.Length * 2);
        for (int i = 0; i < count; i++)
        {
            var c = contacts[i];
            if (!c || c is TerrainCollider || c.transform.IsChildOf(transform)) continue;
            var tree = c.GetComponentInParent<SceneryImpact>();
            if (tree && !tree.IsActivated)
            {
                Vector3 dir = Direction(tree.transform.position - to, heading);
                tree.ActivatePhysics(tree.transform.position + Vector3.up * 1.5f, (dir + Vector3.up * .55f) * treeImpulse);
                continue;
            }
            HitBystander(c, to, damage, 14, crushed);
            if (aborted || defeated) return;
        }
    }

    private void Blast(Vector3 p, float radius, float amount, Vector2 impulse)
    {
        crushed.Clear();
        if (attack == Attack.Eruption) Sweep(p, p, radius, amount);
        else Sweep(site, waveOrigin, radius, amount);
        if (aborted || defeated) return;
        if (Flat(Target - p).magnitude > radius + (Occupied ? 1.25f : .15f) ||
            Centre.y > p.y + radius + 1) return;
        Launch(Direction(Target - p, heading), amount, impulse);
    }

    // Sample the advancing rim against the ground at each target, including on hills.
    private Collider[] waveContacts = new Collider[128];
    private void SweepWave(float radius)
    {
        var half = new Vector3(radius, waveRadius + waveHeight, radius);
        int count;
        while ((count = Physics.OverlapBoxNonAlloc(waveOrigin, half, waveContacts, Quaternion.identity,
            impactLayers, QueryTriggerInteraction.Ignore)) == waveContacts.Length)
            System.Array.Resize(ref waveContacts, waveContacts.Length * 2);
        for (int i = 0; i < count; i++)
        {
            var c = waveContacts[i];
            if (!c || c is TerrainCollider || c.transform.IsChildOf(transform)) continue;
            var bounds = c.bounds;
            var point = bounds.ClosestPoint(waveOrigin);
            float distance = Flat(point - waveOrigin).magnitude;
            if (distance > radius || distance < previousRadius || bounds.min.y > Ground(point).y + waveHeight) continue;
            HitBystander(c, waveOrigin, waveDamage, waveLaunch.x, waveHits);
            if (aborted || defeated) return;
        }
    }

    private void Launch(Vector3 direction, float damage, Vector2 impulse)
    {
        if (age < nextHit) return;
        nextHit = age + hitCooldown;
        if (phase == Phase.Chase) Shake(Target, biteShake);
        if (!horde.TarotTerrain.IsInsidePlayableArea(Target + direction * 7, 2))
        {
            Vector3 center = terrain.transform.position + terrain.terrainData.size * .5f;
            direction = Direction(center - Target, -direction);
        }
        Vector3 velocity = direction * impulse.x + Vector3.up * impulse.y;
        if (Occupied) Occupied.TryApplyChunkyLaunch(velocity, Vector3.Cross(direction, Vector3.up) * 2.4f);
        else player.TryApplyChunkyLaunch(velocity);
        DamageTarget(damage);
    }
}
