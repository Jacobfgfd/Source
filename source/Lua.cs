// C# 5 / .NET Framework 4.8 / Windows x64
using System;
using System.Text;
using System.Threading;
using MoonSharp.Interpreter;

namespace Sixteen {
    public class LuaApi {
        readonly Engine engine;readonly StringBuilder output=new StringBuilder();
        public LuaApi(Engine host){engine=host;}
        public string Output{get{return output.ToString();}}
        public void Log(string text){if(text!=null)output.AppendLine(text);}
        public void Notify(string text){if(text!=null)engine.Notify(text);}
        public int Players(){return engine.SnapshotPlayers().Length;}
        public int Npcs(){return engine.SnapshotNpcs().Length;}
        public string PlayerName(int i){Entity[] list=engine.SnapshotPlayers();return i>=0&&i<list.Length?list[i].Name:"";}
        public double PlayerHealth(int i){Entity[] list=engine.SnapshotPlayers();return i>=0&&i<list.Length?list[i].Health:0;}
        public double PlayerDistance(int i){Entity[] list=engine.SnapshotPlayers();return i>=0&&i<list.Length?list[i].Distance:0;}
        public double PlayerX(int i){Entity[] list=engine.SnapshotPlayers();return i>=0&&i<list.Length?list[i].Head.X:0;}
        public double PlayerY(int i){Entity[] list=engine.SnapshotPlayers();return i>=0&&i<list.Length?list[i].Head.Y:0;}
        public double PlayerZ(int i){Entity[] list=engine.SnapshotPlayers();return i>=0&&i<list.Length?list[i].Head.Z:0;}
        public string NpcName(int i){Entity[] list=engine.SnapshotNpcs();return i>=0&&i<list.Length?list[i].Name:"";}
        public double NpcHealth(int i){Entity[] list=engine.SnapshotNpcs();return i>=0&&i<list.Length?list[i].Health:0;}
        public double NpcDistance(int i){Entity[] list=engine.SnapshotNpcs();return i>=0&&i<list.Length?list[i].Distance:0;}
        public double NpcX(int i){Entity[] list=engine.SnapshotNpcs();return i>=0&&i<list.Length?list[i].Head.X:0;}
        public double NpcY(int i){Entity[] list=engine.SnapshotNpcs();return i>=0&&i<list.Length?list[i].Head.Y:0;}
        public double NpcZ(int i){Entity[] list=engine.SnapshotNpcs();return i>=0&&i<list.Length?list[i].Head.Z:0;}
        public double LocalX(){return engine.LocalPosition().X;}
        public double LocalY(){return engine.LocalPosition().Y;}
        public double LocalZ(){return engine.LocalPosition().Z;}
        public bool Teleport(double x,double y,double z){return engine.Teleport(new V3((float)x,(float)y,(float)z));}
        public bool SetWalkSpeed(double value){return engine.SetWalkSpeed((float)value);}
        public bool CameraLook(double yaw,double pitch){return engine.CameraLook(yaw,pitch);}
        public bool Chat(string text){return engine.Chat(text);}
    }
    sealed class LuaHost {
        readonly Engine engine;
        static bool registered;
        const string Prelude=@"function players()
    local list = {}
    for i = 0, game.Players() - 1 do
        list[#list + 1] = { name = game.PlayerName(i), health = game.PlayerHealth(i), distance = game.PlayerDistance(i), x = game.PlayerX(i), y = game.PlayerY(i), z = game.PlayerZ(i) }
    end
    return list
end
function npcs()
    local list = {}
    for i = 0, game.Npcs() - 1 do
        list[#list + 1] = { name = game.NpcName(i), health = game.NpcHealth(i), distance = game.NpcDistance(i), x = game.NpcX(i), y = game.NpcY(i), z = game.NpcZ(i) }
    end
    return list
end
function localPosition()
    return { x = game.LocalX(), y = game.LocalY(), z = game.LocalZ() }
end
function teleport(x, y, z) return game.Teleport(x, y, z) end
function walkspeed(value) return game.SetWalkSpeed(value) end
function camera(yaw, pitch) return game.CameraLook(yaw, pitch) end
function chat(text) return game.Chat(text) end
";
        public LuaHost(Engine host){
            engine=host;
            if(!registered){UserData.RegisterType(typeof(LuaApi));registered=true;}
        }
        public bool Run(string code,out string output,out string error){
            LuaApi api=new LuaApi(engine);
            try{
                Script script=new Script(CoreModules.Preset_HardSandbox);
                script.Globals["game"]=api;
                script.Globals["log"]=(Action<string>)(api.Log);
                script.Globals["print"]=(Action<string>)(api.Log);
                script.Globals["notify"]=(Action<string>)(api.Notify);
                script.DoString(Prelude,null,"prelude");
                script.DoString(code??"",null,"user");
                output=api.Output;error="";return true;
            }catch(Exception ex){
                output=api.Output;error=ex.Message;return false;
            }
        }
    }
}
