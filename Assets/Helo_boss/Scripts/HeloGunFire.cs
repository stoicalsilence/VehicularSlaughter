using System.Collections.Generic;
using UnityEngine;

/// <summary>Small, bounded, reusable ballistic tracer pool; swept hits, no rigidbodies.</summary>
internal sealed class HeloGunFire
{
    private sealed class Bullet { public Vector3 position,direction; public float age; public LineRenderer line; public Transform ignoreRoot; }
    private readonly List<Bullet> active = new List<Bullet>(32);
    private readonly Stack<Bullet> free = new Stack<Bullet>(32);
    private readonly RaycastHit[] hits = new RaycastHit[48];
    private readonly GameObject root;
    private readonly ArmedRunBoss owner;
    private readonly HordeManager horde;
    private readonly PlayerHealth player;
    private readonly PlayerVehicleInteractor interactor;
    private readonly Material material;
    private readonly bool ownsMaterial;
    private bool disposed;
    public HeloGunFire(ArmedRunBoss owner,HordeManager horde,PlayerHealth player,Material tracerMaterial)
    {
        this.owner=owner;this.horde=horde;this.player=player; interactor=player.GetComponent<PlayerVehicleInteractor>();
        root=new GameObject("HELO gun projectiles");root.transform.SetParent(owner.transform,false);
        if(tracerMaterial!=null) material=tracerMaterial;
        else { var shader=Shader.Find("Sprites/Default"); if(shader!=null){material=new Material(shader);ownsMaterial=true;} }
    }
    public void Launch(Vector3 p,Vector3 direction,Transform ignoreRoot=null)
    {
        if(disposed || active.Count>=32 || direction.sqrMagnitude<.001f)return;
        Bullet b;
        if(free.Count>0)b=free.Pop();
        else
        {
            var go=new GameObject("Gun tracer",typeof(LineRenderer));go.transform.SetParent(root.transform,false);
            var line=go.GetComponent<LineRenderer>();line.sharedMaterial=material;line.useWorldSpace=true;line.positionCount=2;
            line.startWidth=.065f;line.endWidth=.025f;line.startColor=new Color(1f,.88f,.48f);line.endColor=new Color(1f,.35f,.08f,.3f);
            line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;line.receiveShadows=false;
            b=new Bullet{line=line};
        }
        b.ignoreRoot=ignoreRoot ? ignoreRoot : owner.transform;
        b.position=p;b.direction=direction.normalized;b.age=0f;b.line.gameObject.SetActive(true);
        b.line.SetPosition(0,p);b.line.SetPosition(1,p-b.direction*.25f);active.Add(b);
    }
    private bool Running => !disposed && horde!=null && horde.IsRunning && owner!=null && !owner.IsDefeated && player!=null && player.CurrentHealth>0f;
    public void Tick(float dt,float speed,float life,float playerDamage,float carDamage,bool friendlyFire,float hordeDamage,LayerMask layers)
    {
        if(!Running)return;
        for(int i=active.Count-1;i>=0 && Running;--i)
        {
            Bullet b=active[i];float travel=Mathf.Max(.1f,speed)*Mathf.Min(dt,Mathf.Max(0f,life-b.age));b.age+=dt;
            if(travel<=0f){Release(i,b);continue;}
            int n=Physics.RaycastNonAlloc(b.position,b.direction,hits,travel,layers,QueryTriggerInteraction.Ignore);
            RaycastHit[] list=hits;if(n==hits.Length){list=Physics.RaycastAll(b.position,b.direction,travel,layers,QueryTriggerInteraction.Ignore);n=list.Length;}
            Collider nearest=null;float best=float.PositiveInfinity;Vector3 point=Vector3.zero, hitNormal=Vector3.up;
            for(int j=0;j<n;j++)
            {
                Collider c=list[j].collider;if(c==null || list[j].distance>=best || c.transform.IsChildOf(b.ignoreRoot))continue;
                HordeEnemy e=c.GetComponentInParent<HordeEnemy>();if(e!=null && (!friendlyFire || e.IsDead))continue;
                nearest=c;best=list[j].distance;point=list[j].point;hitNormal=list[j].normal;
            }
            if(nearest!=null)
            {
                // Release before damage: a fatal hit can synchronously dispose the entire encounter.
                Release(i,b);
                var car=nearest.GetComponentInParent<CarController>();
                if(car!=null)
                {
                    if(interactor!=null && interactor.IsInVehicle && interactor.currentCarController==car && !car.IsVehicleWrecked)owner.DamageTarget(carDamage);
                }
                else if(nearest.GetComponentInParent<PlayerHealth>()==player)
                    owner.DamageTarget(interactor!=null && interactor.IsInVehicle?carDamage:playerDamage);
                else if(nearest is TerrainCollider) owner.GroundStrike(point,hitNormal);
                else if(friendlyFire)
                {
                    var enemy=nearest.GetComponentInParent<HordeEnemy>();
                    if(enemy!=null && !enemy.IsDead)enemy.TakeDamage(hordeDamage,point,0f,0);
                    else
                    {
                        var structure=nearest.GetComponentInParent<DestructibleEnemyStructure>();
                        if(structure && structure.Boss!=owner)structure.TakeDamage(hordeDamage,point,0f,0);
                    }
                }
                continue;
            }
            b.position+=b.direction*travel;b.line.SetPosition(0,b.position);b.line.SetPosition(1,b.position-b.direction*Mathf.Min(1.7f,b.age*speed));
            if(b.age>=life)Release(i,b);
        }
    }
    private void Release(int index,Bullet b){active.RemoveAt(index);b.line.gameObject.SetActive(false);free.Push(b);}
    public void Dispose()
    {
        if(disposed)return;disposed=true;active.Clear();free.Clear();
        if(root!=null){root.SetActive(false);Object.Destroy(root);}if(ownsMaterial && material!=null)Object.Destroy(material);
    }
}
