using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public static class OfficeArtUpgrade {
 const string Root="Office Art Upgrade";
 const string Dir="Assets/OrbCombat/Art/OfficeUpgrade";
 static Transform group;
 static Material Mat(string name, Color color) {
  var path=Dir+"/"+name+".mat"; var m=AssetDatabase.LoadAssetAtPath<Material>(path);
  if(!m){var shader=Shader.Find("Universal Render Pipeline/Lit"); if(!shader) shader=Shader.Find("Standard"); m=new Material(shader); AssetDatabase.CreateAsset(m,path);}
  m.color=color; EditorUtility.SetDirty(m); return m;
 }
 static GameObject Shape(string name, Vector3 pos, Vector3 scale, Material m, PrimitiveType type=PrimitiveType.Cube, Transform parent=null){
  var g=GameObject.CreatePrimitive(type); g.name=name; g.transform.SetParent(parent?parent:group,false); g.transform.position=pos; g.transform.localScale=scale; Object.DestroyImmediate(g.GetComponent<Collider>()); g.GetComponent<Renderer>().sharedMaterial=m; return g;
 }
 static Color C(string hex){ColorUtility.TryParseHtmlString("#"+hex,out var c);return c;}
 [MenuItem("Tools/OrbCombat/Apply Office Visual Overhaul V2")]
 public static void Apply(){
  if(EditorApplication.isPlaying){EditorUtility.DisplayDialog("Office Art","Exit Play mode first.","OK");return;}
  var scene=SceneManager.GetActiveScene(); bool wood=scene.name=="Level02_MeetingRoom";
  if(!wood && scene.name!="Level01_HROffice"){EditorUtility.DisplayDialog("Office Art","Open Level01_HROffice or Level02_MeetingRoom first.","OK");return;}
  if(!EditorUtility.DisplayDialog("Office Art V2","Replace generated art in this scene? Save a backup first.","Apply","Cancel"))return;
  if(GameObject.Find(Root)) Object.DestroyImmediate(GameObject.Find(Root));
  if(!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets/OrbCombat/Art","OfficeUpgrade");
  group=new GameObject(Root).transform;
  var a=Mat(wood?"WoodA":"CarpetA",C(wood?"A98260":"303E65")); var b=Mat(wood?"WoodB":"CarpetB",C(wood?"B58D69":"35456C")); var seam=Mat(wood?"WoodSeam":"CarpetSeam",C(wood?"88664C":"303B5B"));
  string[] floors=wood?new[]{"Meeting Room Floor"}:new[]{"HR Office Floor","Open Office Floor"};
  foreach(var name in floors){var f=GameObject.Find(name); if(!f)continue; var r=f.GetComponent<Renderer>(); if(!r)continue; var bounds=r.bounds; r.sharedMaterial=seam; float dx=wood?1.8f:1f,dz=wood?.38f:1f; int nx=Mathf.CeilToInt(bounds.size.x/dx),nz=Mathf.CeilToInt(bounds.size.z/dz); dx=bounds.size.x/nx; dz=bounds.size.z/nz;
   for(int i=0;i<nx;i++)for(int j=0;j<nz;j++) Shape("Floor tile",new Vector3(bounds.min.x+(i+.5f)*dx,bounds.max.y+.006f,bounds.min.z+(j+.5f)*dz),new Vector3(dx-.018f,.012f,dz-.018f),((i+j)%2==0?a:b));
  }
  Bounds footprint=new Bounds(); bool first=true; foreach(var n in floors){var f=GameObject.Find(n);if(!f)continue;var r=f.GetComponent<Renderer>();if(!r)continue;if(first){footprint=r.bounds;first=false;}else footprint.Encapsulate(r.bounds); var q=r.bounds; Shape("Building foundation",new Vector3(q.center.x,q.min.y-1.3f,q.center.z),new Vector3(q.size.x,2.6f,q.size.z),Mat("Facade",C("625469"))); for(int k=0;k<Mathf.FloorToInt(q.size.x/1.6f);k++){float xx=q.min.x+.8f+k*1.6f;Shape("Warm facade window",new Vector3(xx,q.min.y-1.2f,q.min.z-.025f),new Vector3(1.15f,1.1f,.05f),Mat("WarmWindow",C("F3BB79")));}}
  var road=Mat("Asphalt",C("353B49"));var pavement=Mat("Pavement",C("8B8990"));var stripe=Mat("RoadMark",C("D6CBB2"));var green=Mat("Leaves",C("657C48"));var trunk=Mat("Trunk",C("68503C"));var building=Mat("Building",C("626578"));var glass=Mat("Windows",C("D4AD76"));var blue=Mat("CarBlue",C("527D9B"));var yellow=Mat("CarYellow",C("C59A49"));var dark=Mat("CarGlass",C("303C50"));
  Shape("City ground",new Vector3(0,-3.1f,0),new Vector3(100,.2f,100),road);
  foreach(int side in new[]{-1,1}){
   float x=footprint.center.x+side*(footprint.extents.x+1.7f); Shape("Sidewalk",new Vector3(x,-2.85f,0),new Vector3(3,.18f,70),pavement);
   Shape("Far sidewalk",new Vector3(footprint.center.x+side*(footprint.extents.x+11f),-2.85f,0),new Vector3(3,.18f,70),pavement);
   for(int i=-7;i<=7;i++){float z=i*4; Shape("Lane marking",new Vector3(footprint.center.x+side*(footprint.extents.x+6f),-2.74f,z),new Vector3(.12f,.02f,1.7f),stripe); if(i%2==0){Shape("Tree trunk",new Vector3(x,-2.35f,z),new Vector3(.18f,.8f,.18f),trunk);Shape("Tree crown",new Vector3(x,-1.55f,z),new Vector3(1.5f,1.3f,1.5f),green,PrimitiveType.Sphere);}}
   for(int i=-2;i<=2;i++){float z=i*11+side*2;float cx=footprint.center.x+side*(footprint.extents.x+4.5f); Shape("Car body",new Vector3(cx,-2.4f,z),new Vector3(1.55f,.65f,3),i%2==0?blue:yellow);Shape("Car cabin",new Vector3(cx,-1.98f,z),new Vector3(1.2f,.4f,1.55f),dark); Shape("Building",new Vector3(footprint.center.x+side*(footprint.extents.x+17f),1.1f,z),new Vector3(8,3,8),building); for(int j=-2;j<=2;j++)Shape("Roof detail",new Vector3(footprint.center.x+side*(footprint.extents.x+17f),2.62f,z+j*1.2f),new Vector3(4,.04f,.55f),glass);}
  }
  foreach(int side in new[]{-1,1}){float z=side*(wood?10:13);Shape("Cross sidewalk",new Vector3(0,-2.85f,z),new Vector3(25,.18f,2),pavement);for(int i=-5;i<=5;i++)Shape("Crosswalk",new Vector3(i*.65f,-2.74f,z+side*4),new Vector3(.35f,.02f,2.5f),stripe);}
  string[] actors=wood?new[]{"Player","Northwest chaser","Northeast chaser","Laser manager"}:new[]{"Player - HR","HR Chaser","Open Office Chaser","Open Office Patrol"};
  for(int i=0;i<actors.Length;i++) AddActor(actors[i],i==0?"SM_Chr_Business_Male_01":i==3?"SM_Chr_Boss_Male_01":"SM_Chr_Business_Female_01");
  foreach(var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))if(light.type==LightType.Directional){light.color=C("FFE0C2");light.shadows=LightShadows.Soft;}
  AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(scene); Debug.Log("Office art added. Inspect and save the scene after testing.");
 }
 static void AddActor(string name,string prefab){
 var actor=GameObject.Find(name);if(!actor)return;
 var old=actor.transform.Find("Office Character Visual");if(old)Object.DestroyImmediate(old.gameObject);
 var previous=actor.GetComponent<OfficeCharacterMotion>();if(previous)Object.DestroyImmediate(previous);
 var root=new GameObject("Office Character Visual").transform;root.SetParent(actor.transform,false);root.position=new Vector3(actor.transform.position.x,0.12f,actor.transform.position.z);root.localScale=new Vector3(1/actor.transform.lossyScale.x,1/actor.transform.lossyScale.y,1/actor.transform.lossyScale.z);
 var motion=actor.AddComponent<OfficeCharacterMotion>();motion.body=root;motion.original=actor.GetComponent<Renderer>();if(motion.original){motion.original.enabled=true;motion.original.forceRenderingOff=true;}
 bool player=name.StartsWith("Player"),boss=prefab.Contains("Boss");var skin=Mat("Skin",C("E9B58D"));var hair=Mat("Hair",C("49302B"));var suit=Mat(player?"Shirt":boss?"PurpleSuit":"RedSuit",C(player?"F2EEE7":boss?"644080":"B93842"));var pants=Mat("Pants",C("283044"));var tie=Mat("Tie",C("317DB6"));var eye=Mat("Eyes",C("29212A"));
 System.Func<string,Vector3,Vector3,Material,Transform,GameObject> part=(n,p,s,m,parent)=>{var g=GameObject.CreatePrimitive(PrimitiveType.Sphere);g.name=n;g.transform.SetParent(parent,false);g.transform.localPosition=p;g.transform.localScale=s;Object.DestroyImmediate(g.GetComponent<Collider>());g.GetComponent<Renderer>().sharedMaterial=m;return g;};
 part("Torso",new Vector3(0,.56f,0),new Vector3(.55f,.65f,.4f),suit,root);part("Head",new Vector3(0,1.09f,0),new Vector3(.72f,.72f,.65f),skin,root);part("Hair cap",new Vector3(0,1.34f,-.06f),new Vector3(.75f,.37f,.67f),hair,root);
 for(int i=-1;i<=1;i+=2){part("Eye",new Vector3(i*.14f,1.12f,.29f),new Vector3(.075f,.11f,.055f),eye,root);var leg=new GameObject("Leg pivot").transform;leg.SetParent(root,false);leg.localPosition=new Vector3(i*.14f,.36f,0);part("Leg",new Vector3(0,-.13f,0),new Vector3(.2f,.36f,.23f),pants,leg);part("Shoe",new Vector3(0,-.28f,.06f),new Vector3(.23f,.15f,.32f),eye,leg);var arm=new GameObject("Arm pivot").transform;arm.SetParent(root,false);arm.localPosition=new Vector3(i*.31f,.73f,0);part("Sleeve",new Vector3(0,-.14f,0),new Vector3(.18f,.34f,.19f),suit,arm);part("Hand",new Vector3(0,-.3f,0),new Vector3(.16f,.17f,.16f),skin,arm);if(i<0){motion.leftLeg=leg;motion.leftArm=arm;}else{motion.rightLeg=leg;motion.rightArm=arm;}}
 part("Tie",new Vector3(0,.61f,.2f),new Vector3(.09f,.3f,.04f),tie,root);
 }
}
