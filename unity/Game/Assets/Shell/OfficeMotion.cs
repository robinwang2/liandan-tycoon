using System;
using System.Linq;
using UnityEngine;

namespace Liandan.Shell
{
    public sealed partial class Office
    {
        float motionTime,streetElapsed,lampElapsed,targetHeat,heat,releaseLeft;
        Fire? fire;
        sealed class Fire
        {
            readonly Renderer[] indicators;
            readonly Light light;
            readonly Color glow=ColorOf("36d9dc");
            public Fire(GameObject furnace)
            {
                indicators=furnace.transform.Find("status-lights").GetComponentsInChildren<Renderer>();
                light=Child("Cluster light",furnace.transform).AddComponent<Light>();
                light.transform.localPosition=new Vector3(0,2.6f,-.5f);
                light.type=LightType.Point; light.color=glow;
                light.range=9; light.shadows=LightShadows.None;
            }
            public void Step(float capability,float release,MaterialPropertyBlock props)
            {
                float load=capability+release*1.5f;
                light.intensity=.4f+5*load;
                props.Clear();
                props.SetColor(Emission,glow*(.35f+2.8f*load));
                foreach(var renderer in indicators)renderer.SetPropertyBlock(props);
            }
        }

        Transform? lift;
        (Transform node,Vector3 rest,Vector3 slide)[] doors=Array.Empty<(Transform,Vector3,Vector3)>();
        float liftFloor,liftStart,liftEnd,rideAge,rideDuration,doorTime,idleTime,cameraStart,cameraTarget;
        float cameraHeight,startHeight,liftBounce;
        int direction;
        bool followRide,pendingRelease;

        void BindLift(GameObject car,bool ride,float from,float oldTarget,float oldHeight)
        {
            lift=car.transform;
            // Direct meshes and all FBX LODs use the same named door pivots.
            doors=car.GetComponentsInChildren<Transform>(true)
                .Where(t=>PartName(t.name,"elevator_car") is "door_left" or "door_right")
                .Select(t=>{
                    bool left=PartName(t.name,"elevator_car")=="door_left";
                    var delta=t.parent.InverseTransformVector(car.transform.TransformVector(Vector3.forward*(left?.42f:-.42f)));
                    return(t,t.localPosition,delta);
                }).ToArray();
            float stop=active.floor<0?active.floors-1:active.floor;
            liftFloor=ride?from:stop;
            cameraTarget=ride?oldTarget:active.target;
            cameraHeight=ride?oldHeight:active.h;direction=-1;idleTime=2.4f;
            if(ride)StartRide(stop,true);
            PositionLift();
        }
        void StartRide(float to,bool follow)
        {
            liftStart=liftFloor;liftEnd=to;rideAge=0;doorTime=0;
            rideDuration=Mathf.Clamp(.55f+.17f*Mathf.Abs(to-liftStart),.6f,1.5f);
            followRide=follow;cameraStart=cameraTarget;startHeight=cameraHeight;
        }
        void PositionLift()
        {
            var p=lift!.localPosition;
            p.y=active.groundY+liftFloor*active.floorHeight;lift.localPosition=p;
            float open=doorTime>1.35f?(1.7f-doorTime)/.35f:Mathf.Clamp01(doorTime/.45f);
            foreach(var door in doors)door.node.localPosition=door.rest+door.slide*open;
        }
        void StepLift(float dt)
        {
            if(lift==null)return;
            if(rideDuration>0)
            {
                rideAge+=dt;
                float u=Mathf.Clamp01(rideAge/rideDuration);
                float e=u<.5f?4*u*u*u:1-Mathf.Pow(2-2*u,3)*.5f;
                liftFloor=Mathf.Lerp(liftStart,liftEnd,e);
                if(followRide)
                {
                    cameraTarget=Mathf.Lerp(cameraStart,active.target,e);
                    cameraHeight=Mathf.Lerp(startHeight,active.h,e);
                    Frame(0f,immediate:false);
                }
                if(u>=1){rideDuration=0;doorTime=1.7f;idleTime=2.4f;liftBounce=0.0001f;PositionIndoorLamps();}
            }
            else
            {
                if(liftBounce>0f)
                {
                    liftBounce+=dt;
                    if(liftBounce>.9f)liftBounce=0f;
                }
                doorTime=Mathf.Max(0,doorTime-dt);
                if(active.floor<0 && (idleTime-=dt)<=0)
                {
                    if(liftFloor<=0)direction=1;
                    if(liftFloor>=active.floors-1)direction=-1;
                    StartRide(liftFloor+direction,false);
                }
            }
            PositionLift();
        }

        public void PlayRelease()
        {
            if(fire!=null && ownModel)pendingRelease=true;
        }
        void Update()=>AdvanceMotion(Time.deltaTime);

        // Edit-mode captures and the player advance the same clock and bindings.
        public void AdvanceMotion(float dt)
        {
            if(active==null)return;
            motionTime+=dt;
            if(dt>0)
            {
                if(endingFilm==null)
                {
                    if(!dragging)orbitTime+=dt;
                    Frame(dt,immediate:false);
                    StepEnvironment(dt);
                }
                UpdateCutaways(dt,false);
            }
            UpdateFounderPreview(dt);
            StepLift(dt);
            if(pendingRelease && rideDuration<=0){releaseLeft=1.6f;pendingRelease=false;}
            heat=Mathf.Lerp(heat,targetHeat,1-Mathf.Exp(-dt*3));
            releaseLeft=Mathf.Max(0,releaseLeft-dt);
            fire?.Step(heat,releaseLeft/1.6f,block);
            foreach(var worker in workers)worker.Step(motionTime,dt);
            UpdateChairs(dt,snap:false);
            streetElapsed+=dt;
            if(streetElapsed>=1f/30 || dt==0)
            {
                foreach(var joint in joints)joint.Step(motionTime);
                StepStreet(streetElapsed);streetElapsed=0;
            }
            StepDelivery(dt);
            lampElapsed+=dt;
            if(lampElapsed>=.08f || dt==0)
            {
                foreach(var lamp in lamps)lamp.Step(motionTime,block);
                lampElapsed=0;
            }
            endingFilm?.Advance(dt);
        }

        void ClearMotion()
        {
            workers.Clear();staff.Clear();chairs.Clear();joints.Clear();lamps.Clear();
            cars=Array.Empty<Car>();pedestrians=Array.Empty<Transform>();doors=Array.Empty<(Transform,Vector3,Vector3)>();
            vanWheels=Array.Empty<Rotation>();van=parcel=null;rearDoor=null!;lift=null;fire=null;
            pendingRelease=false;rideDuration=doorTime=releaseLeft=liftBounce=0;desiredRacks=0;tripTime=-1;
            streetElapsed=lampElapsed=0;heat=targetHeat;
        }
    }
}
