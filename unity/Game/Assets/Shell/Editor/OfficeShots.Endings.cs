using System;
using System.Collections.Generic;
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
            var ids=new[]{"bankrupt","ipo","ousted","jail","giant","agi_good","agi_bad","acquired","sellout","unicorn","small","zombie","banned"};
            var failures=new List<string>();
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
                    var stats=FurnaceShots.WriteFirstShot(camera,folder,$"{id}-{frame}");
                    var pairs=office.EndingIntersections();
                    // Measure baseline from the exact same camera & timestamp with ending FX muted.
                    office.SetEndingFxMuted(true);
                    var baseline=FurnaceShots.MeasureFirstShot(camera);
                    office.SetEndingFxMuted(false);
                    float deltaLum=stats.MeanLum-baseline.MeanLum;
                    string summary=$"Office ending audit {id}-{frame}: intersections={pairs.Count} meanLum={stats.MeanLum:F4} baseLum={baseline.MeanLum:F4} deltaLum={deltaLum:+0.0000;-0.0000} white97={stats.White97*100:F2}% clippedWhite={stats.ClippedWhite*100:F2}%";
                    if(pairs.Count>0)summary+=" ["+string.Join(", ",pairs)+"]";
                    Debug.Log(summary);
                    if(pairs.Count!=0)failures.Add($"{id}-{frame}: intersections={pairs.Count} ({string.Join(", ",pairs)})");
                    if(deltaLum>0.12f)failures.Add($"{id}-{frame}: overexposed meanLum={stats.MeanLum:F4} > baseLum+0.12 ({baseline.MeanLum+0.12f:F4})");
                    if(stats.White97>0.03f)failures.Add($"{id}-{frame}: pure white (>0.97) area {stats.White97*100:F2}% > 3.00%");
                    if(stats.ClippedWhite>0.03f)failures.Add($"{id}-{frame}: clipped white area {stats.ClippedWhite*100:F2}% > 3.00%");
                }
                office.AdvanceMotion(1f/60);
                if(!office.EndingFinished)throw new InvalidOperationException(id+" did not finish");
                office.StopEnding();
            }
            if(failures.Count>0)
                throw new InvalidOperationException("Ending shots audit failed:\n"+string.Join("\n",failures));
            Debug.Log($"Liandan ending shots OK: {ids.Length} x 4 PNG, 0 intersections, exposure OK, "+folder);
        }
    }
}
