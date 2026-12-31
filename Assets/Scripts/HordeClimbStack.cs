using System.Collections.Generic;
using UnityEngine;

// Probe once for the occupied span. A larger crowd can attack both exposed edges.
internal sealed class HordeClimbSite
{
    private readonly HordeClimbStack first = new HordeClimbStack();
    private readonly HordeClimbStack second = new HordeClimbStack();
    private MeshCollider span;
    private Vector3 crest, outward;
    private float nextProbe, readyAt;
    private bool usable, oppositeClear, split;
    private int nearby;
    internal bool Active => usable && Time.time >= readyAt;

    internal void Clear()
    {
        first.Clear();
        second.Clear();
        span = null;
        usable = oppositeClear = split = false;
        nextProbe = 0f;
    }

    internal void Tick(Vector3 target, LayerMask ground, float delay, float dt)
    {
        if (Time.time >= nextProbe)
        {
            Physics.Raycast(target + Vector3.up * .4f, Vector3.down, out var hit, 3.6f,
                ground, QueryTriggerInteraction.Ignore);
            var current = hit.collider as MeshCollider;
            if (span != current || (usable && !current))
            {
                Clear();
                span = current;
                readyAt = Time.time + delay;
                usable = span && !span.attachedRigidbody && FindEdges(ground);
            }
            nextProbe = Time.time + .2f;
        }
        if (!Active) return;
        nearby = 0;
        first.Tick(dt);
        if (split) second.Tick(dt);
    }

    internal void Approach(HordeEnemy bot, Vector3 position, ref Vector3 target)
    {
        if ((position - crest).sqrMagnitude > 26f * 26f || bot.IsKnockedBack || position.y >= crest.y - 1f)
            return;
        nearby++;
        bool opposite = split && Vector3.Dot(position - crest, outward) < 0f;
        (opposite ? second : first).Approach(bot, position, ref target);
    }

    internal void Recruit(float interval)
    {
        first.Recruit(interval);
        if (split) second.Recruit(interval);
        // Keep both approaches until the player leaves, even as the group thins out.
        if (oppositeClear && nearby >= 18) split = true;
    }

    // Only consider a raised, open span. Ordinary walls and solid rocks keep wall climbing.
    private bool FindEdges(LayerMask ground)
    {
        Bounds bounds = span.bounds;
        if (bounds.size.y < 4f || !span.sharedMesh) return false;
        Vector3 origin = bounds.center;
        origin.y = bounds.max.y + 1f;
        if (!span.Raycast(new Ray(origin, Vector3.down), out var roof, bounds.size.y + 2f))
            return false;
        origin.y = bounds.min.y - 1f;
        if (!span.Raycast(new Ray(origin, Vector3.up), out var underside, bounds.size.y + 2f) ||
            underside.point.y < bounds.center.y) return false;

        // Work in the placed mesh's axes, including random yaw, slope and scale.
        Vector3 size = Vector3.Scale(span.sharedMesh.bounds.size, span.transform.lossyScale);
        Vector3 axis = size.x < size.z ? span.transform.right : span.transform.forward;
        outward = Vector3.ProjectOnPlane(axis, Vector3.up).normalized;
        crest = roof.point;
        if (!first.Place(span, crest, outward, underside.point.y, ground))
        {
            outward = -outward;
            return first.Place(span, crest, outward, underside.point.y, ground);
        }
        oppositeClear = second.Place(span, crest, -outward, underside.point.y, ground);
        return true;
    }
}

internal sealed class HordeClimbStack
{
    private Vector3 foot, outward, crest;
    private float nextJoin;
    private const float StepOut = 1.45f;
    private const float Reach = 1.8f;

    // Bottom to top. The first 'count' members are planted, the remainder are climbing.
    private readonly List<HordeEnemy> members = new List<HordeEnemy>(12);
    private int count;
    private float deadline, releaseDistance;
    private HordeEnemy candidate;
    private float closest;

    internal void Clear()
    {
        if (members.Count > 0) DropFrom(0);
        candidate = null;
    }

    internal bool Place(MeshCollider span, Vector3 top, Vector3 direction, float underside, LayerMask ground)
    {
        crest = top;
        outward = direction;
        Bounds bounds = span.bounds;
        // Trace outwards until the entire drop beside the lip is clear.
        for (float distance = 1f; distance <= 8f; distance += .5f)
        {
            Vector3 probe = crest + outward * distance;
            probe.y = bounds.max.y + 1f;
            if (span.Raycast(new Ray(probe, Vector3.down), out _, bounds.size.y + 2f)) continue;
            probe += outward * .85f;
            if (!Physics.Raycast(probe, Vector3.down, out var floor, 30f, ground,
                    QueryTriggerInteraction.Ignore) || floor.collider == span || floor.normal.y < .8f)
                return false;
            foot = floor.point;
            releaseDistance = Mathf.Max(.7f, distance - 1.2f);
            float rise = crest.y - foot.y;
            if (rise < 4f || rise > 18f || underside - foot.y < 3f) return false;
            return !Physics.CheckCapsule(foot + Vector3.up, foot + Vector3.up * rise,
                .68f, ground, QueryTriggerInteraction.Ignore);
        }
        return false;
    }

    private void DropFrom(int index)
    {
        for (int i = index; i < members.Count; i++)
            if (members[i]) members[i].LeaveStack();
        members.RemoveRange(index, members.Count - index);
        count = Mathf.Min(count, index);
        nextJoin = Time.time + .6f;
    }

    internal void Tick(float dt)
    {
        candidate = null;
        closest = float.PositiveInfinity;
        if (members.Count == 0) return;

        float height = foot.y;
        for (int i = 0; i < members.Count; i++)
        {
            var bot = members[i];
            if (!bot || !bot.InStack || bot.IsDead)
            {
                // Shooting a support out drops everything above it.
                if (i < count) { DropFrom(i); return; }
                members.RemoveAt(i--);
                continue;
            }

            Bounds bounds = bot.BodyBounds;
            Vector3 slot = foot;
            slot.y = height;
            if (i < count)
            {
                bot.SteerInStack(slot, outward, dt);
                height += bounds.size.y;
                continue;
            }

            bool building = height < crest.y - Reach;
            float clear = building ? height : Mathf.Max(height, crest.y) + .25f;
            Vector3 destination = slot;
            destination.y = clear;
            if (i > 0 && (bounds.min.y < clear - .12f || (building && i > count)))
            {
                // Cling to the outside of the column, then step onto the previous bot.
                destination += outward * StepOut;
            }
            else if (!building)
            {
                destination.x = crest.x;
                destination.z = crest.z;
                if (Vector3.Dot(bounds.center - crest, outward) < releaseDistance)
                {
                    deadline = Time.time + 8f;
                    bot.LeaveStack();
                    members.RemoveAt(i--);
                    continue;
                }
            }
            else if (i == count && (bounds.center - (slot + Vector3.up * bounds.extents.y)).sqrMagnitude < .36f)
            {
                count++;
                height += bounds.size.y;
                deadline = Time.time + 8f;
            }
            bot.SteerInStack(destination, -outward, dt);
        }
        // Free a blocked approach rather than suspending enemies indefinitely.
        if (members.Count > count && Time.time > deadline) DropFrom(count);
    }

    internal void Approach(HordeEnemy bot, Vector3 position, ref Vector3 target)
    {

        Vector3 delta = position - foot;
        if (delta.sqrMagnitude > 22f * 22f) return;
        bool nearGround = Mathf.Abs(delta.y) <= 3.5f;
        delta.y = 0f;
        // Leave the builders some room instead of driving the entire crowd into the base.
        target = members.Count == 0 ? foot : foot + delta.normalized * 3.6f;
        if (count > 0 && delta.sqrMagnitude < 25f && Vector3.Dot(delta, outward) < 0f)
        {
            Vector3 side = Vector3.Cross(Vector3.up, outward);
            target = foot + side * Mathf.Sign(Vector3.Dot(side, delta)) * 3.6f + outward * 1.5f;
            return;
        }
        if (Time.time < nextJoin || members.Count >= 12 || !nearGround ||
            (count == 0 && members.Count > 0)) return;
        if (count > 0) delta -= outward * StepOut;
        float distance = delta.sqrMagnitude;
        if (distance >= closest || distance > (count == 0 ? 1.5f : 12f)) return;
        candidate = bot;
        closest = distance;
    }

    internal void Recruit(float interval)
    {
        if (!candidate) return;
        if (members.Count == count) deadline = Time.time + 8f;
        members.Add(candidate);
        nextJoin = Time.time + interval;
        candidate.SteerInStack(count == 0 ? foot : foot + outward * StepOut + Vector3.up, -outward, Time.fixedDeltaTime);
    }
}
