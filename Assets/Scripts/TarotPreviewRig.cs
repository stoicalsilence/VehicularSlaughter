using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Three isolated, manually rendered cameras. No preview assets or materials are mutated.</summary>
internal sealed class TarotPreviewRig : IDisposable
{
    private sealed class Slot
    {
        public Transform root, pivot;
        public Camera camera;
        public Light key;
        public RenderTexture texture;
        public GameObject model;
        public RawImage image;
        public float yaw = float.NaN, pitch = float.NaN, light = float.NaN;
    }
    private readonly Slot[] slots = new Slot[3];
    private readonly GameObject root;
    private readonly int layer;
    private readonly float fill, tilt;
    private readonly int width, height;

    public TarotPreviewRig(int previewLayer, Vector3 origin, int textureWidth, int textureHeight, float fit, float maxTilt)
    {
        layer=previewLayer; width=Mathf.Clamp(textureWidth,128,1024); height=Mathf.Clamp(textureHeight,128,1536);
        fill=Mathf.Clamp(fit,.5f,.98f); tilt=Mathf.Clamp(maxTilt,0f,15f);
        root=new GameObject("Tarot Preview Stage (Runtime)"); root.transform.position=origin;
    }
    public static bool IsRenderOnly(GameObject prefab)
    {
        if(prefab==null || prefab.scene.IsValid()) return false;
        // Intentionally require plain mesh assets: never instantiate a gameplay prefab or run its scripts.
        foreach(Component c in prefab.GetComponentsInChildren<Component>(true))
            if(c==null || (!(c is Transform) && !(c is MeshFilter) && !(c is MeshRenderer))) return false;
        return prefab.GetComponentInChildren<MeshRenderer>(true)!=null;
    }
    public void Prepare(int index, TarotCardDefinition card, GameObject fallback, RawImage image)
    {
        GameObject prefab=card.previewPrefab!=null?card.previewPrefab:fallback;
        if(!IsRenderOnly(prefab)) throw new InvalidOperationException("Assign a render-only prefab/FBX asset for "+card.displayName+" (Transform/MeshFilter/MeshRenderer only).");
        Slot s=slots[index];
        if(s==null) slots[index]=s=CreateSlot(index);
        ReleaseModel(s);
        s.image=image; s.yaw=s.pitch=s.light=float.NaN;
        var mount=new GameObject("Centered card"); s.model=mount; mount.layer=layer;
        mount.transform.SetParent(s.pivot,false); s.pivot.localRotation=Quaternion.identity;
        GameObject clone=UnityEngine.Object.Instantiate(prefab,mount.transform,false);
        clone.transform.localRotation=Quaternion.Euler(card.previewEuler)*clone.transform.localRotation;
        foreach(Transform t in clone.GetComponentsInChildren<Transform>(true)) t.gameObject.layer=layer;
        clone.SetActive(true);
        var renderers=clone.GetComponentsInChildren<MeshRenderer>(true);
        if(card.frontMaterial!=null)
        {
            MeshRenderer target=string.IsNullOrEmpty(card.frontRendererPath)?renderers[0]:
                clone.transform.Find(card.frontRendererPath)?.GetComponent<MeshRenderer>();
            if(target==null) throw new InvalidOperationException("Front renderer not found: "+card.displayName);
            Material[] materials=target.sharedMaterials;
            if(card.frontMaterialSlot<0 || card.frontMaterialSlot>=materials.Length) throw new InvalidOperationException("Invalid front material slot: "+card.displayName);
            materials[card.frontMaterialSlot]=card.frontMaterial; target.sharedMaterials=materials;
        }
        foreach(var renderer in renderers)
        {
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows=false;
        }
        Bounds b=GetBounds(renderers);
        float max=Mathf.Max(b.size.x,Mathf.Max(b.size.y,b.size.z));
        if(max<.00001f || float.IsNaN(max) || float.IsInfinity(max)) throw new InvalidOperationException("Empty/invalid card bounds: "+card.displayName);
        mount.transform.localScale=Vector3.one*(2.5f/max);
        b=GetBounds(renderers);
        mount.transform.position+=s.pivot.position-b.center;
        // Full yaw rotation plus pitch tilt. Avoid excessive empty space for thin cards.
        float horizontal=Mathf.Sqrt(b.extents.x*b.extents.x+b.extents.z*b.extents.z);
        float vertical=b.extents.y;
        float sin=Mathf.Sin(tilt*Mathf.Deg2Rad);
        float aspect=(float)width/height;
        s.camera.orthographicSize=Mathf.Max(.05f,Mathf.Max(vertical+horizontal*sin,(horizontal+vertical*sin)/aspect)/fill);
        image.texture=s.texture; image.color=Color.white;
        Pose(index,180f,0f,0f,true);
    }
    private static Bounds GetBounds(MeshRenderer[] renderers)
    {
        Bounds b=default; bool found=false;
        foreach(var r in renderers)
        {
            if(!r.enabled || !r.gameObject.activeInHierarchy) continue;
            if(!found){b=r.bounds;found=true;} else b.Encapsulate(r.bounds);
        }
        if(!found) throw new InvalidOperationException("Card needs an active MeshRenderer.");
        return b;
    }
    private Slot CreateSlot(int index)
    {
        var s=new Slot();slots[index]=s;
        s.root=new GameObject("Card "+(index+1)).transform;s.root.SetParent(root.transform,false);s.root.localPosition=Vector3.right*(index*32f);
        s.pivot=new GameObject("Card pivot").transform;s.pivot.SetParent(s.root,false);
        var camObject=new GameObject("Preview camera");camObject.transform.SetParent(s.root,false);camObject.transform.localPosition=new Vector3(0,0,-6);
        s.camera=camObject.AddComponent<Camera>();s.camera.enabled=false;s.camera.orthographic=true;
        s.camera.clearFlags=CameraClearFlags.SolidColor;s.camera.backgroundColor=Color.clear;
        s.camera.cullingMask=1<<layer;s.camera.nearClipPlane=.1f;s.camera.farClipPlane=12f;
        s.camera.allowHDR=false;s.camera.allowMSAA=false;s.camera.useOcclusionCulling=false;s.camera.renderingPath=RenderingPath.Forward;
        s.texture=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32){name="Tarot card "+(index+1),antiAliasing=1,filterMode=FilterMode.Bilinear,useMipMap=false,autoGenerateMips=false};
        if(!s.texture.Create()) throw new InvalidOperationException("Cannot create tarot RenderTexture.");
        s.camera.targetTexture=s.texture;s.camera.aspect=(float)width/height;
        s.key=MakeLight(s.root,"Gold key",new Vector3(-2,3,-4),new Color(1f,.91f,.74f),2.1f);
        MakeLight(s.root,"Soft fill",new Vector3(2,-1,-3),new Color(.83f,.88f,1f),.8f);
        MakeLight(s.root,"Rear edge",new Vector3(0,2,3),new Color(1f,.86f,.63f),1.2f);
        return s;
    }
    private Light MakeLight(Transform parent,string name,Vector3 position,Color color,float intensity)
    {
        var go=new GameObject(name);go.transform.SetParent(parent,false);go.transform.localPosition=position;
        var l=go.AddComponent<Light>();l.type=LightType.Point;l.color=color;l.intensity=intensity;l.range=9f;l.cullingMask=1<<layer;l.shadows=LightShadows.None;l.renderMode=LightRenderMode.ForcePixel;return l;
    }
    public void Pose(int index,float yaw,float pitch,float light,bool force=false)
    {
        Slot s=slots[index];if(s==null || s.model==null)return;
        if(!force && Mathf.Abs(Mathf.DeltaAngle(s.yaw,yaw))<.075f && Mathf.Abs(s.pitch-pitch)<.075f && Mathf.Abs(s.light-light)<.025f)return;
        s.yaw=yaw;s.pitch=pitch;s.light=light;
        s.pivot.localRotation=Quaternion.Euler(pitch,yaw,0);
        s.key.transform.localPosition=new Vector3(-2f+light*3.5f,3f,-4f);
        s.camera.Render();
    }
    private static void ReleaseModel(Slot s)
    {
        if(s.image!=null)s.image.texture=null;
        if(s.model!=null){s.model.SetActive(false);UnityEngine.Object.Destroy(s.model);s.model=null;}
    }
    public void Dispose()
    {
        foreach(Slot s in slots)
        {
            if(s==null)continue;ReleaseModel(s);
            if(s.camera!=null)s.camera.targetTexture=null;
            if(s.texture!=null){s.texture.Release();UnityEngine.Object.Destroy(s.texture);}
        }
        if(root!=null){root.SetActive(false);UnityEngine.Object.Destroy(root);}
    }
}
