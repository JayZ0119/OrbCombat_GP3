using UnityEngine;
public class OfficeCharacterMotion : MonoBehaviour {
 public Transform body, leftLeg, rightLeg, leftArm, rightArm;
 public Renderer original;
 Vector3 previous; float phase;
 void OnEnable(){previous=transform.position;}
 void LateUpdate(){
  var delta=transform.position-previous; previous=transform.position; delta.y=0;
  float speed=delta.magnitude/Mathf.Max(Time.deltaTime,.001f);
  if(speed>.08f){body.rotation=Quaternion.Slerp(body.rotation,Quaternion.LookRotation(delta),Time.deltaTime*12);phase+=Time.deltaTime*12;}
  float swing=Mathf.Sin(phase)*Mathf.Clamp01(speed)*28;
  leftLeg.localRotation=Quaternion.Euler(swing,0,0);rightLeg.localRotation=Quaternion.Euler(-swing,0,0);
  leftArm.localRotation=Quaternion.Euler(-swing*.6f,0,0);rightArm.localRotation=Quaternion.Euler(swing*.6f,0,0);
  if(original){bool visible=original.enabled; foreach(var r in body.GetComponentsInChildren<Renderer>())r.enabled=visible; original.forceRenderingOff=true;}
 }
}
