using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>One closed cubic B-spline, sampled by distance for both the mesh and every axle.</summary>
public sealed class LocoTrack : MonoBehaviour
{
    [Header("Route")]
    [Min(8)] public float borderInset = 25f;
    [Range(.05f,.58f)] public float inletDepth = .43f;
    [Range(.12f,.4f)] public float inletWidth = .26f;
    [Min(2)] public float clearance = 3.6f;
    public LayerMask scenery = 1 | (1 << 7) | (1 << 10);
    [Tooltip("Reject bends that would make adjacent chassis intersect.")]
    [Range(14,40)] public float maximumBend = 26f;
    [Header("Rails and sleepers")]
    public Material rail, sleeper;
    [Range(1,4)] public float gauge = 2.45f;
    [Min(.6f)] public float sleeperSpacing = 1.24f;
    [Min(.05f)] public float railHeight = .26f;
    [Range(.5f,3)] public float sampleSpacing = 1f;

    public float Length { get; private set; }
    private Vector3[] points;
    private Vector3[] rights;
    private float step;
    private Terrain terrain;
    private readonly List<Mesh> meshes = new List<Mesh>();
    private float Ground(Vector3 p) => terrain.SampleHeight(p) + terrain.transform.position.y;

    public bool Build(TerrainGenerator generator,float carSpacing)
    {
        terrain = generator.terrain;
        Vector3 size = terrain.terrainData.size, centre = terrain.transform.position + size * .5f;
        float inset = borderInset + (generator.createBoundaryWalls ? generator.boundaryInset : 0f);
        if (Mathf.Min(size.x,size.z) < 2 * inset + 80 || !rail || !sleeper) return false;
        transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        var obstacles = new List<Bounds>();
        // One broad phase, then work entirely in the horizontal plane. Trees are breakable.
        foreach (var col in Physics.OverlapBox(centre,size*.5f,Quaternion.identity,scenery,QueryTriggerInteraction.Ignore))
        {
            if (col is TerrainCollider || col.attachedRigidbody || col.GetComponentInParent<SceneryImpact>() ||
                col.GetComponentInParent<HordeEnemy>() ||
                col.GetComponentInParent<PlayerHealth>() || col.GetComponentInParent<RunBoss>()) continue;
            Bounds b = col.bounds;
            if (b.size.y < .35f || b.size.x > size.x*.5f || b.size.z > size.z*.5f) continue;
            b.center = new Vector3(b.center.x,centre.y,b.center.z);
            obstacles.Add(b);
        }

        for (int attempt=0; attempt<5; attempt++)
        {
            var nodes = Plan(centre, size, inset + attempt*2, obstacles, generator.seed + 157 * attempt,
                inletDepth * (1f - .12f * attempt));
            Sample(nodes);
            if (Clear(obstacles, centre.y,carSpacing)) return true;
        }
        Debug.LogWarning("LOCO could not find a clear route on this terrain.", this);
        return false;
    }

    private Vector3[] Plan(Vector3 centre, Vector3 size, float inset, List<Bounds> obstacles, int seed, float depthLimit)
    {
        const int side = 48, count = side*4;
        var random = new System.Random(seed);
        var nodes = new Vector3[count];
        for (int edge=0; edge<4; edge++)
        {
            float dip = .32f + .36f*(float)random.NextDouble();
            float depth = depthLimit * (.7f + .3f*(float)random.NextDouble());
            Quaternion turn = Quaternion.Euler(0,edge*90,0);
            for (int j=0; j<side; j++)
            {
                float t = (float)j/side;
                Vector3 v = turn * new Vector3(2*t-1,0,1);
                float r = Mathf.Pow(Mathf.Pow(v.x,6)+Mathf.Pow(v.z,6),-1f/6f);
                float bow = Mathf.Cos(Mathf.PI * Mathf.Clamp01(Mathf.Abs(t-dip)/inletWidth));
                r *= 1f - .5f * depth * (1f+bow) - .036f*Mathf.Sin(4*Mathf.PI*t);
                nodes[edge*side+j] = centre + Vector3.Scale(v,new Vector3(size.x*.5f-inset,0,size.z*.5f-inset))*r;
            }
        }
        // Repel the nearest section as a unit so the two ends of a car always take the same detour.
        var next = new Vector3[count];
        var lengths = new float[count+1];
        for (int pass=0;pass<15;pass++)
        {
            // Redistribute control points by arc length. Otherwise the inside of a deep
            // indentation bunches up and creates a much tighter radius than the outer run.
            for(int i=1;i<=count;i++)lengths[i]=lengths[i-1]+Vector3.Distance(nodes[i-1],nodes[i%count]);
            int segment=1;
            for(int i=0;i<count;i++)
            {
                float d=lengths[count]*i/count;
                while(segment<count && lengths[segment]<d)segment++;
                next[i]=Vector3.Lerp(nodes[segment-1],nodes[segment%count],
                    Mathf.InverseLerp(lengths[segment-1],lengths[segment],d));
            }
            System.Array.Copy(next,nodes,count);
            foreach (var b in obstacles)
            {
                float best = clearance+3;
                int at = -1;
                Vector3 push = Vector3.zero;
                for (int i=0;i<count;i++)
                {
                    Vector3 a=nodes[i], d=nodes[(i+1)%count]-a;
                    if (Mathf.Abs(a.x-b.center.x)>b.extents.x+best+Mathf.Abs(d.x) ||
                        Mathf.Abs(a.z-b.center.z)>b.extents.z+best+Mathf.Abs(d.z))continue;
                    Vector3 p=a+d*Mathf.Clamp01(Vector3.Dot(b.center-a,d)/Mathf.Max(.01f,d.sqrMagnitude));
                    Vector3 delta=p-b.ClosestPoint(p);
                    float dist=delta.magnitude;
                    if(dist>=best) continue;
                    Vector3 normal=Vector3.Cross(d,Vector3.up).normalized;
                    if(Vector3.Dot(p-b.center,normal)<0) normal=-normal;
                    float edge=Mathf.Abs(normal.x)*b.extents.x+Mathf.Abs(normal.z)*b.extents.z;
                    push=normal*Mathf.Clamp(edge+clearance+2-Vector3.Dot(p-b.center,normal),0,6);
                    best=dist; at=i;
                }
                if(at<0) continue;
                for(int j=-4;j<=5;j++)
                    nodes[(at+j+count)%count]+=push*(.5f+.5f*Mathf.Cos((j-.5f)*Mathf.PI/5f));
            }
            for(int i=0;i<count;i++)
            {
                Vector3 p=Vector3.Lerp(nodes[i],(nodes[(i+count-1)%count]+nodes[(i+1)%count])*.5f,.4f);
                Vector3 limit=size*.5f-Vector3.one*Mathf.Max(9,inset*.45f);
                next[i]=Vector3.Min(centre+limit,Vector3.Max(centre-limit,p));
            }
            var swap=nodes;nodes=next;next=swap;
        }
        return nodes;
    }

    private bool Clear(List<Bounds> obstacles,float y,float spacing)
    {
        float minDot=Mathf.Cos(maximumBend*Mathf.Deg2Rad);
        for(float d=0;d<Length;d+=2)
        {
            Vector3 a=At(d-spacing),b=At(d),c=At(d+spacing);
            if(Vector3.Dot((b-a).normalized,(c-b).normalized)<minDot)return false;
        }
        foreach(var b in obstacles)
        {
            for(int i=0;i<points.Length;i+=2)
            {
                Vector3 p=points[i];p.y=y;
                if(Mathf.Abs(p.x-b.center.x)>b.extents.x+clearance)continue;
                if(b.SqrDistance(p)<clearance*clearance)return false;
            }
        }
        return true;
    }

    private void Sample(Vector3[] nodes)
    {
        int n=nodes.Length;
        var raw=new Vector3[n*12+1];
        var distances=new float[raw.Length];
        for(int i=0;i<raw.Length;i++)
        {
            int k=i/12;
            float t=(i%12)/12f, u=1-t;
            Vector3 p=(nodes[(k+n-1)%n]*(u*u*u)+nodes[k%n]*(4-6*t*t+3*t*t*t)
                +nodes[(k+1)%n]*(4-6*u*u+3*u*u*u)+nodes[(k+2)%n]*(t*t*t))/6f;
            p.y=Ground(p)+railHeight;
            raw[i]=p;
            if(i>0)distances[i]=distances[i-1]+Vector3.Distance(p,raw[i-1]);
        }
        Length=distances[raw.Length-1];
        points=new Vector3[Mathf.CeilToInt(Length/sampleSpacing)];
        step=Length/points.Length;
        int index=1;
        for(int i=0;i<points.Length;i++)
        {
            float d=step*i;
            while(index<raw.Length-1 && distances[index]<d)index++;
            points[i]=Vector3.Lerp(raw[index-1],raw[index],Mathf.InverseLerp(distances[index-1],distances[index],d));
        }

        // Bank both rails and the rolling stock together across the hillside. Raising the
        // lower shoulder slightly keeps the ties out of the dirt on the steepest crossfalls.
        int count=points.Length;
        rights=new Vector3[count];
        for(int i=0;i<count;i++)
        {
            Vector3 p=points[i];
            Vector3 right=Vector3.Cross(Vector3.up,points[(i+1)%count]-points[(i+count-1)%count]).normalized;
            float leftGround=Ground(p-right*gauge*.5f),rightGround=Ground(p+right*gauge*.5f);
            float bank=Mathf.Clamp((rightGround-leftGround)/gauge,-.28f,.28f);
            rights[i]=(right+Vector3.up*bank).normalized;
            points[i].y=railHeight+Mathf.Max(rightGround-rights[i].y*gauge*.5f,leftGround+rights[i].y*gauge*.5f);
        }
    }

    public Vector3 At(float distance)
    {
        float f=Mathf.Repeat(distance,Length)/step;
        int i=Mathf.Min((int)f,points.Length-1);
        return Vector3.Lerp(points[i],points[(i+1)%points.Length],f-i);
    }

    public void Pose(float distance,float wheelBase,out Vector3 position,out Quaternion rotation)
    {
        Vector3 a=At(distance-wheelBase*.5f),b=At(distance+wheelBase*.5f);
        position=(a+b)*.5f;
        Vector3 right=RightAt(distance-wheelBase*.5f)+RightAt(distance+wheelBase*.5f);
        rotation=Quaternion.LookRotation(b-a,Vector3.Cross(b-a,right));
    }

    private Vector3 RightAt(float distance)
    {
        float f=Mathf.Repeat(distance,Length)/step;
        int i=Mathf.Min((int)f,points.Length-1);
        return Vector3.Lerp(rights[i],rights[(i+1)%points.Length],f-i);
    }

    // Separate short meshes keep culling local. Rails and ties are visual, with no wheel-catching colliders.
    public void LayRails()
    {
        var vertices=new List<Vector3>(6000);
        var uv=new List<Vector2>(6000);
        var steel=new List<int>(6000);
        var wood=new List<int>(4000);
        void Face(Vector3 a,Vector3 b,Vector3 c,Vector3 d,List<int> indices)
        {
            int k=vertices.Count;
            vertices.Add(a);vertices.Add(b);vertices.Add(c);vertices.Add(d);
            float w=Vector3.Distance(a,b)*.5f,h=Vector3.Distance(a,d)*.5f;
            uv.Add(Vector2.zero);uv.Add(new Vector2(w,0));uv.Add(new Vector2(w,h));uv.Add(new Vector2(0,h));
            indices.Add(k);indices.Add(k+1);indices.Add(k+2);indices.Add(k);indices.Add(k+2);indices.Add(k+3);
        }
        void Beam(Vector3 a,Vector3 b,Vector3 rightA,Vector3 rightB,Vector3 down,List<int> indices,bool cap)
        {
            Vector3 p=a-rightA,q=b-rightB,r=b+rightB,s=a+rightA;
            Face(p,q,r,s,indices);
            Face(q,p,p+down,q+down,indices);Face(s,r,r+down,s+down,indices);
            if(cap){Face(p,s,s+down,p+down,indices);Face(r,q,q+down,r+down,indices);}
        }

        float tie=0, spacing=Length/Mathf.Round(Length/sleeperSpacing);
        for(int i=0;i<points.Length;i++)
        {
            float distance=i*step;
            Vector3 a=points[i],b=points[(i+1)%points.Length];
            Vector3 x=rights[i],y=rights[(i+1)%points.Length];
            for(int sign=-1;sign<=1;sign+=2)
                Beam(a+x*(sign*gauge*.5f),b+y*(sign*gauge*.5f),x*.09f,y*.09f,Vector3.down*.17f,steel,false);
            while(tie<(i+1)*step)
            {
                Vector3 c=At(tie)-Vector3.up*.15f;
                Vector3 half=RightAt(tie)*(gauge*.5f+.46f);
                Vector3 width=Vector3.Cross(Vector3.up,half).normalized*.17f;
                Beam(c-half,c+half,width,width,Vector3.down*.52f,wood,true);
                tie+=spacing;
            }
            if(i%72!=71 && i!=points.Length-1)continue;
            var mesh=new Mesh{name="LOCO track section"};
            meshes.Add(mesh);
            mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.subMeshCount=2;
            mesh.SetTriangles(steel,0);mesh.SetTriangles(wood,1);mesh.RecalculateNormals();mesh.RecalculateTangents();
            var go=new GameObject(mesh.name,typeof(MeshFilter),typeof(MeshRenderer));
            go.transform.SetParent(transform,false);
            go.GetComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.GetComponent<MeshRenderer>();
            renderer.sharedMaterials=new[]{rail,sleeper};
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            vertices.Clear();uv.Clear();steel.Clear();wood.Clear();
        }
    }

    private void OnDestroy(){foreach(var mesh in meshes) if(mesh) Destroy(mesh);}
}
