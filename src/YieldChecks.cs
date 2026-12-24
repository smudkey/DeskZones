namespace DeskZones;

sealed partial class Desktop
{
    async Task YieldChecks()
    {
        var root=Path.GetDirectoryName(paths.Home)!;
        if (!demo || !shot || !Path.GetFileName(root).StartsWith("Sandbox-")) throw new IOException("Sandbox only");
        var log=Path.Combine(root,"yield.txt");
        void Check(bool success,string label)
        {
            File.AppendAllText(log,(success?"PASS ":"FAIL ")+label+Environment.NewLine);
            if (!success) throw new IOException(label);
        }
        bool Located(Zone z)
        {
            var host=zones[z.Id];
            if (Embedded) return shell!.At(z.Id,Area(z));
            if (floating) return floats[z.Id].Left==surface.Left+z.X && floats[z.Id].Top==surface.Top+z.Y;
            return Canvas.GetLeft(host)==z.X && Canvas.GetTop(host)==z.Y;
        }
        bool Clear()=>layout.Zones.All(a=>a.X>=0 && a.Y>=0 && Area(a).Right<=W && Area(a).Bottom<=H &&
            Located(a) && layout.Zones.All(b=>a==b || PlacementRules.Clear(Area(a),Area(b))));
        Check(prefs.AutoYield,"on by default");
        layout.ManualPosition=prefs.ManualDock=true;
        Zone Block(string name,double x,double y)=>new() { Name=name,X=x,Y=y,Width=260,Height=130 };
        var a=Block("项目资料",0,0);
        var b=Block("常用应用",0,140);
        var c=Block("临时文件",0,280);
        var pin=Block("固定分区",270,0);
        pin.Locked=true;
        layout.Zones=[a,b,c,pin];
        void Reset()
        {
            a.X=b.X=c.X=a.Y=pin.Y=0; b.Y=140; c.Y=280; pin.X=270;
            foreach (var item in layout.Zones)
            {
                item.Width=260; item.Height=130; item.Closed=false;
                item.YieldHome=null;
            }
            Draw();
        }
        foreach (var mode in new[]{"panel","floating","native"})
        {
            if (mode=="floating") Detach();
            if (mode=="native") { Reveal(); Embed(); }
            Reset();await Task.Delay(170);
            Check(Clear() && (mode!="native" || Embedded) && (mode!="floating" || floating), mode+" initial hosts");
            b.YieldHome=new(40,150);
            var home=layout.Zones.Select(Geometry.Of).ToArray();
            var drag=new ZoneDrag(this,a,Area(a));
            var hosts=zones.Values.ToArray();
            if (Embedded) CaptureNative("yield-before");
            drag.Move(new(0,140),true);
            Check(Clear() && a.Y==140 && b.Y==0 && c.Y==280 && b.YieldHome==null,mode+" adjacent swap");
            drag.Move(new(0,280),true);
            Check(Clear() && a.Y==280 && b.Y==0 && c.Y==140 && pin.X==270,mode+" cascade towards vacancy");
            if (Embedded) { await Task.Delay(120); CaptureNative("yield-after"); }
            drag.Move(new(270,0),true);
            Check(Clear() && pin.X==270 && pin.Y==0 && b.Y==140 && c.Y==280,mode+" locked target and transient restoration");
            drag.Move(new(0,0),true);
            Check(Clear() && layout.Zones.Select(Geometry.Of).SequenceEqual(home),mode+" reverse drag restores geometry and fold state");
            for (int y=0;y<=280;y+=5)
            {
                drag.Move(new(0,y),false);
                if (!Clear()) throw new IOException(mode+" overlap during continuous sweep at "+y);
            }
            drag.Finish();
            Check(a.Y==280 && b.Y==0 && c.Y==140 && zones.Values.SequenceEqual(hosts),mode+" sweep reuses hosts with snapping disabled");
            if (Embedded)
            {
                SaveNow();Reconnect();await Task.Delay(160);
                Check(Clear() && a.Y==280 && b.Y==0 && c.Y==140,"native order after reconnect");
            }
        }
        Reset();pin.X=0;pin.Y=430;b.X=270;b.Y=0;c.X=540;c.Y=0;Draw();
        DragZone(a,Area(a),new(540,0),false,true);
        Check(Clear() && a.X==540 && b.X==0 && c.X==270,"horizontal insertion and two followers");
        Reset(); b.Closed=true;c.Closed=true;c.Y=192;Draw();
        DragZone(a,Area(a),new(0,140),false,true);
        Check(Clear() && a.Y==140 && b.Closed && c.Closed && b.Height==130 && c.Height==130,"collapsed neighbours keep expanded height");
        Reset();prefs.AutoYield=false;
        DragZone(a,Area(a),new(0,140),false,true);
        Check(Clear() && b.Y==140 && c.Y==280,"disabled behaviour leaves neighbours in place");
        prefs.AutoYield=true;
        Reset();a.X=270;a.Y=140;b.X=c.X=W-260;b.Y=H-270;c.Y=H-130;Draw();
        DragZone(a,Area(a),new(W-260-a.X,H-130-a.Y),false,true);
        Check(Clear() && Area(a).Right==W && Area(a).Bottom==H && Area(c)!=Area(a),"bottom-right edge yields inward");
        Reset();a.Width=b.Width=c.Width=W;pin.X=0;pin.Y=420;pin.Width=W;pin.Height=H-420;Draw();
        DragZone(a,Area(a),new(0,70),false,false);
        Check(Clear() && b.Y==140 && c.Y==280 && pin.Y==420 && waitingZones.Count==0,"no room: no partial push, resize or hidden zones");
        File.AppendAllText(log,"OK"+Environment.NewLine);
    }
}
