using System;
using System.IO;
using System.Text.Json.Nodes;
using UnityEditor.SceneManagement;
using UnityEngine;
using Liandan.Shell;

namespace Liandan.EditorTools
{
    public static partial class OfficeShots
    {
        public static void CaptureEndings()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var camera=Whitebox.Create(); camera.aspect=16f/9;
            var office=camera.GetComponent<Office>();
            string folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../Build/office-shots/endings"));
            Directory.CreateDirectory(folder);
            string root=Environment.GetEnvironmentVariable("LIANDAN_REPO")??Path.Combine(Application.dataPath,"../../..");
            var specs=JsonNode.Parse(File.ReadAllText(Path.Combine(root,"src/data/tables/defs.json")))!["ENDINGS"]!;
            var ids=new[]{"bankrupt","ipo","ousted","jail","giant","agi_good","agi_bad","acquired","sellout"};
            foreach(string id in ids)
            {
                int level=id=="giant"?8:id=="bankrupt"?2:4;
                int racks=id is "agi_good" or "agi_bad"?6:3;
                office.Show("sz",level,"d_nanshan","chat",-1,racks,new[]{"res","eng","ops","biz"},session:new object());
                int seconds=(int)specs[id]!["seconds"]!;
                if(seconds<5 || seconds>12)throw new InvalidDataException(id+" duration "+seconds);
                office.BeginEnding(id,seconds);
                int tick=0;
                for(int frame=0;frame<4;frame++)
                {
                    int target=(int)Math.Round(seconds*60*frame/3.0);
                    while(tick<target){office.AdvanceMotion(1f/60);tick++;}
                    FurnaceShots.WriteFirstShot(camera,folder,$"{id}-{frame}");
                }
                office.AdvanceMotion(1f/60);
                if(!office.EndingFinished)throw new InvalidOperationException(id+" did not finish");
                office.StopEnding();
            }
            Debug.Log($"Liandan ending shots OK: {ids.Length} x 4 PNG, "+folder);
        }
    }
}
