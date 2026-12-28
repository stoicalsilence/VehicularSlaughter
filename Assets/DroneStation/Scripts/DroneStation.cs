using TMPro;
using UnityEngine;

/// <summary>One-use, non-blocking defense objective, driven by HordeManager's run clock.</summary>
[DisallowMultipleComponent]
public sealed class DroneStation : MonoBehaviour
{
    [Header("Defense")]
    [SerializeField, Min(1f)] private float captureRadius = 10f;
    [SerializeField, Min(.1f)] private float captureSeconds = 15f;
    [SerializeField, Min(0f)] private float completedRemainSeconds = 4f;
    [Tooltip("Keep the station available while the player is defending, even if its lifetime expires.")]
    [SerializeField] private bool protectWhileCapturing = true;
    [Header("Prefab references")]
    [SerializeField] private BuddyBot buddyPrefab;
    internal BuddyBot BuddyPrefab => buddyPrefab;
    [SerializeField] private Transform dockedDrone;
    [SerializeField] private Transform[] dockingArms;
    [SerializeField] private Renderer[] statusLights;
    [SerializeField] private MeshFilter groundRing;
    [SerializeField] private Renderer groundRingRenderer;
    [SerializeField] private TextMeshPro statusText;
    [SerializeField] private ParticleSystem chargeParticles;
    [SerializeField] private ParticleSystem finalChargeParticles;
    [SerializeField] private GameObject launchEffect;
    [SerializeField] private CrateBeacon beacon;
    [SerializeField] private HUDCompassMarker compassMarker;
    [Header("Audio")]
    [SerializeField] private AudioSource chargingLoop;
    [SerializeField] private AudioClip activationSound;
    [SerializeField] private AudioClip milestoneSound;
    [SerializeField] private AudioClip deploymentSound;
    internal AudioClip DeploymentSound => deploymentSound;
    [SerializeField, Min(1f)] private float deploymentFullVolumeRange = 24f;
    [SerializeField, Min(1f)] private float deploymentMaxRange = 200f;
    [Header("Appearance")]
    [SerializeField, Min(.02f)] private float ringWidth = .32f;
    [SerializeField, Min(.01f)] private float groundLift = .13f;
    [SerializeField, Min(1f)] private float textVisibleDistance = 42f;
    [SerializeField, Min(0f)] private float armOpenAngle = 38f;
    private HordeManager manager;
    private Terrain terrain;
    private Mesh runtimeRing;
    private MaterialPropertyBlock block;
    private Quaternion[] closedArms;
    private Vector3 dockPosition;
    private Quaternion dockRotation;
    private float progress, displayProgress, expiresAt, completeAge, age, armOpen;
    private bool initialized, insideLast, completed, retired, loopPaused;
    private int lastMilestone, lastTextKey = -1;
    private Camera view;
    private PlayerVehicleInteractor viewSource;
    private static readonly int ProgressId = Shader.PropertyToID("_Progress");
    private static readonly int ActiveId = Shader.PropertyToID("_Active");
    private static readonly int FinishedId = Shader.PropertyToID("_Finished");
    private static readonly int FadeId = Shader.PropertyToID("_Fade");
    private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
    private static readonly Color IdleColor = new Color(1f,.42f,.07f);
    private static readonly Color ChargeColor = new Color(.09f,1f,.83f);
    public float CaptureProgress => Mathf.Clamp01(progress / Mathf.Max(.1f, captureSeconds));
    internal bool IsCapturing => insideLast && !completed && !retired;
    public bool IsConfigured => buddyPrefab != null && buddyPrefab.IsConfigured && dockedDrone != null && groundRing != null && groundRingRenderer != null;

    public void Initialize(HordeManager owner, Terrain ground, float expiry)
    {
        if (initialized) return;
        initialized = true; manager = owner; terrain = ground; expiresAt = expiry;
        if(owner.Player!=null) { viewSource=owner.Player.GetComponentInParent<PlayerVehicleInteractor>(); if(viewSource==null) viewSource=owner.Player.GetComponentInChildren<PlayerVehicleInteractor>(true); }
        block = new MaterialPropertyBlock();
        dockPosition = dockedDrone.localPosition; dockRotation = dockedDrone.localRotation;
        closedArms = new Quaternion[dockingArms != null ? dockingArms.Length : 0];
        for (int i = 0; i < closedArms.Length; i++) if (dockingArms[i] != null) closedArms[i] = dockingArms[i].localRotation;
        BuildTerrainRing();
        SetParticles(chargeParticles, false); SetParticles(finalChargeParticles, false);
        if (chargingLoop != null) { chargingLoop.Stop(); chargingLoop.volume = 0f; }
        UpdatePresentation(0f, false, false);
    }

    public bool ManagedTick(float dt, float elapsed)
    {
        if (retired || !initialized || !isActiveAndEnabled) return false;
        if (manager == null || !manager.IsRunning || manager.Player == null) { Retire(); return false; }
        age += dt;
        if (completed)
        {
            completeAge += dt;
            UpdatePresentation(dt, false, false);
            if (completeAge >= Mathf.Max(.1f, completedRemainSeconds)) { Retire(); return false; }
            return true;
        }
        Vector3 offset = manager.Player.position - transform.position;
        offset.y = 0f;
        bool inside = offset.sqrMagnitude <= captureRadius * captureRadius;
        if (elapsed >= expiresAt && (!protectWhileCapturing || !inside)) { Retire(); return false; }
        bool available = manager.CanDeployBuddy;
        if (inside && available)
        {
            if (!insideLast && activationSound != null) AudioManager.Play3D(activationSound, transform.position, .8f, 1, 2, 70);
            progress = Mathf.Min(Mathf.Max(.1f, captureSeconds), progress + dt);
            int step = Mathf.Min(3, Mathf.FloorToInt(CaptureProgress * 4f));
            if (step > lastMilestone)
            {
                lastMilestone = step;
                if (milestoneSound != null) AudioManager.Play3D(milestoneSound, transform.position, .7f, 1, 2, 65);
            }
            if (CaptureProgress >= 1f && manager.TryDeployBuddy(buddyPrefab, dockedDrone.position, dockedDrone.rotation))
                Complete();
        }
        insideLast = inside && available;
        UpdatePresentation(dt, inside && available && !completed, !available);
        return !retired;
    }

    private void Complete()
    {
        completed = true; completeAge = 0f;
        if (dockedDrone != null) dockedDrone.gameObject.SetActive(false);
        if (beacon != null) { if (beacon.gameObject != gameObject) beacon.gameObject.SetActive(false); else { Transform shaft = transform.Find("Beacon Shaft"); if (shaft != null) shaft.gameObject.SetActive(false); beacon.enabled = false; } }
        if (compassMarker != null) compassMarker.SetVisible(false);
        if (launchEffect != null)
        {
            GameObject fx = Instantiate(launchEffect, transform.position + Vector3.up * .32f, transform.rotation);
            Destroy(fx, 3f);
        }
        if (deploymentSound != null)
            AudioManager.Play3D(deploymentSound, transform.position, 1f, 1f, deploymentFullVolumeRange,
                Mathf.Max(deploymentFullVolumeRange, deploymentMaxRange), priority: 64);
    }

    private void UpdatePresentation(float dt, bool active, bool unavailable)
    {
        float fraction = CaptureProgress;
        displayProgress = completed ? 1f : Mathf.MoveTowards(displayProgress, fraction, dt * 2.8f);
        float pulse = .75f + .25f * Mathf.Sin(age * Mathf.Lerp(2.4f, 11f, fraction));
        Color color = completed ? ChargeColor : Color.Lerp(IdleColor, ChargeColor, active ? .8f + fraction * .2f : fraction * .7f);
        if (statusLights != null)
        {
            block.Clear(); block.SetColor(EmissionId, color * (completed ? 2f * Mathf.Clamp01(1f-completeAge/3f) : active ? (1.3f+fraction*2f)*pulse : .65f));
            foreach (Renderer r in statusLights) if (r != null) r.SetPropertyBlock(block);
        }
        if (groundRingRenderer != null)
        {
            block.Clear(); block.SetFloat(ProgressId, displayProgress); block.SetFloat(ActiveId, active ? 1f : 0f);
            block.SetFloat(FinishedId, completed ? 1f : 0f);
            block.SetFloat(FadeId, completed ? Mathf.Clamp01(1f-completeAge/1.1f) : 1f);
            groundRingRenderer.SetPropertyBlock(block);
        }
        armOpen = Mathf.MoveTowards(armOpen, completed ? 1f : fraction*.12f, dt*(completed?3.5f:1f));
        for (int i = 0; i < closedArms.Length; i++) if (dockingArms[i] != null)
            dockingArms[i].localRotation = closedArms[i] * Quaternion.Euler(armOpen*armOpenAngle,0f,0f);
        if (!completed && dockedDrone != null)
        {
            dockedDrone.localPosition = dockPosition + Vector3.up * (fraction*.23f + Mathf.Sin(age*(2f+fraction*4f))*(.025f+fraction*.045f));
            dockedDrone.localRotation = dockRotation * Quaternion.Euler(0f, Mathf.Sin(age*1.1f)*12f + fraction*18f, 0f);
        }
        SetParticles(chargeParticles, active); SetParticles(finalChargeParticles, active && fraction >= .75f);
        if (chargingLoop != null)
        {
            if (loopPaused) { loopPaused=false; if(active) chargingLoop.UnPause(); }
            if (active && !chargingLoop.isPlaying && chargingLoop.clip != null) chargingLoop.Play();
            chargingLoop.volume = Mathf.MoveTowards(chargingLoop.volume, active ? .3f + .18f*fraction : 0f, dt*2f);
            chargingLoop.pitch = Mathf.Lerp(.8f,1.35f,fraction);
            if (!active && chargingLoop.volume <= .001f && chargingLoop.isPlaying) chargingLoop.Stop();
        }
        if (statusText != null)
        {
            int percent = Mathf.FloorToInt(fraction*100f);
            int key = completed ? 1000 : unavailable ? 2000 : active ? 3000+percent : 4000+percent;
            if (key != lastTextKey)
            {
                lastTextKey = key;
                statusText.text = completed ? "BUDDYBOT DEPLOYED" : unavailable ? "SUPPORT LIMIT REACHED" : active ? "DEPLOYING BUDDYBOT\n"+percent+"%" : fraction > 0f ? "RETURN TO RESUME\n"+percent+"%" : "DRONE STATION\nHOLD THE AREA";
                statusText.color = completed || active ? new Color(.65f,1f,.94f) : new Color(1f,.83f,.48f);
            }
        }
    }

    private void LateUpdate()
    {
        if (!initialized || retired) return;
        if (chargingLoop != null)
        {
            if (Time.timeScale <= 0f && chargingLoop.isPlaying) { chargingLoop.Pause(); loopPaused=true; }
            else if (Time.timeScale > 0f && loopPaused) { loopPaused=false; if(insideLast && !completed) chargingLoop.UnPause(); }
        }
        if (statusText == null) return;
        if(viewSource!=null) view=viewSource.ActiveViewCamera;
        if (view == null || !view.isActiveAndEnabled) view = Camera.main;
        if (view == null) { statusText.enabled = false; return; }
        statusText.enabled = (view.transform.position - transform.position).sqrMagnitude <= textVisibleDistance*textVisibleDistance;
        if (statusText.enabled) statusText.transform.rotation = view.transform.rotation;
    }

    private void BuildTerrainRing()
    {
        const int steps = 160;
        // Three bands: thin inner guide, broad segmented progress track, thin outer guide.
        float[] radii = { captureRadius-ringWidth*.95f, captureRadius-ringWidth*.69f, captureRadius-ringWidth*.5f,
            captureRadius+ringWidth*.5f, captureRadius+ringWidth*.69f, captureRadius+ringWidth*.95f };
        var vertices = new Vector3[(steps+1)*6]; var uv = new Vector2[vertices.Length];
        var triangles = new int[steps*3*6]; int k = 0;
        for (int i = 0; i <= steps; i++)
        {
            float f = i/(float)steps; float a = f*Mathf.PI*2f;
            for (int j=0;j<6;j++)
            {
                Vector3 local = new Vector3(Mathf.Sin(a)*radii[j],0f,Mathf.Cos(a)*radii[j]);
                Vector3 world = transform.TransformPoint(local);
                world.y = terrain != null && terrain.terrainData != null ? terrain.SampleHeight(world)+terrain.transform.position.y+groundLift : transform.position.y+groundLift;
                vertices[i*6+j] = groundRing.transform.InverseTransformPoint(world);
                uv[i*6+j] = new Vector2(f, j/5f);
            }
            if (i==steps) continue;
            for(int j=0;j<6;j+=2)
            {
                int p=i*6+j, n=p+6;
                triangles[k++]=p; triangles[k++]=p+1; triangles[k++]=n;
                triangles[k++]=p+1; triangles[k++]=n+1; triangles[k++]=n;
            }
        }
        runtimeRing = new Mesh { name="Drone station terrain-conforming radius" };
        runtimeRing.vertices=vertices; runtimeRing.uv=uv; runtimeRing.triangles=triangles; runtimeRing.RecalculateBounds();
        groundRing.sharedMesh=runtimeRing;
    }
    private static void SetParticles(ParticleSystem ps, bool playing)
    {
        if (ps==null) return;
        if (playing && !ps.isEmitting) ps.Play(true);
        else if (!playing && ps.isEmitting) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
    }
    public void Retire()
    {
        if (retired) return;
        retired=true; gameObject.SetActive(false); Destroy(gameObject);
    }
    private void OnDestroy() { if (runtimeRing != null) Destroy(runtimeRing); }
    private void OnDisable() { if (chargingLoop != null) chargingLoop.Stop(); }
    private void OnDrawGizmosSelected() { Gizmos.color=Color.cyan; Gizmos.DrawWireSphere(transform.position,captureRadius); }
}
