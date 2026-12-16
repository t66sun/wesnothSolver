using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Web.Script.Serialization;

// Contract test peer. No reference to Solver or any game binaries.
class EngineProbe
{
    static void Main() {
        File.AppendAllText("started",Environment.NewLine);
        Console.OutputEncoding=new UTF8Encoding(false);
        string mode=File.ReadAllText("mode").Trim(),line;
        var json=new JavaScriptSerializer();
        int step=0;
        while((line=Console.ReadLine())!=null) {
            var msg=(Dictionary<string,object>)json.DeserializeObject(line);
            int id=(int)msg["id"];
            string kind=(string)msg["type"];
            if(kind=="quit" || mode=="exit") return;
            if((int)msg["protocol"]!=1 || (int)msg["budgetMs"]<1) return;
            if(kind=="decide") {
                if((string)msg["model"]!="test.bin" || ((object[])msg["tiles"]).Length==0 ||
                   ((object[])msg["units"]).Length==0 || (int)msg["sequence"]!=++step) return;
            }
            object response;
            switch(mode){
            case "hang": System.Threading.Thread.Sleep(8000); return;
            case "bad-json": Console.WriteLine("oops"); continue;
            case "oversize": Console.WriteLine(new string('!',85000));continue;
            case "stale": response=new{protocol=1,id=id-1,type="end"};break;
            case "version": response=new{protocol=2,id,type="end"};break;
            case "stop": response=new{protocol=1,id,type="stop"};break;
            case "recruit":
                if(step==1) response=new{protocol=1,id,type="recruit",hire=1,to=1002};
                else response=new{protocol=1,id,type="move",from=1001,to=2001};
                break;
            case "combat":
                if(kind=="decide") response=new{protocol=1,id,type="query",queries=new object[]{
                    new{type="path",from=1001,to=2001},new{type="combat",from=1001,to=1001,target=1002,weapon=1}}};
                else {
                    if(kind!="results" || ((object[])msg["results"]).Length!=2) return;
                    response=new{protocol=1,id,type="attack",from=1001,to=1001,target=1002,weapon=1};
                }
                break;
            case "weapon": response=new{protocol=1,id,type="attack",from=1001,to=1001,target=1002,weapon=99};break;
            case "blocked": response=new{protocol=1,id,type="recruit",hire=1,to=3003};break;
            case "end": response=new{protocol=1,id,type="end"};break;
            case "live":
                response=new{protocol=1,id,type="end"};
                foreach(Dictionary<string,object> u in (object[])msg["units"]){
                    var reach=(object[])u["reach"];
                    if((int)u["side"]==1 && reach.Length>1 && (int)u["moves"]>0){
                        response=new{protocol=1,id,type="move",from=u["at"],to=reach[1]};
                        break;
                    }
                }
                break;
            default: response=new{protocol=1,id,type="move",from=1001,to=3003};break;
            }
            Console.WriteLine(json.Serialize(response));
        }
    }
}
