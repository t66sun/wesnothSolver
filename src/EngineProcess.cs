using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Collections.Generic;

// One local process per selected engine session. Only bounded UTF-8 JSON lines
// cross the pipe. A timeout invalidates the entire stream, including late output.
internal sealed class EngineProcess : IDisposable
{
    readonly EngineInfo info;
    readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=4194304,RecursionLimit=24};
    Process child;
    readonly object gate=new object();
    bool closed;
    int id;

    internal EngineProcess(EngineInfo info) { this.info=info; }
    Process Start() {
        lock(gate) {
            if(closed) throw new ObjectDisposedException("engine");
            if(child!=null) return child;
            var options=new ProcessStartInfo(info.Executable) {
                WorkingDirectory=Path.GetDirectoryName(info.Executable),
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
                RedirectStandardOutput=true,RedirectStandardError=true,
                StandardOutputEncoding=new UTF8Encoding(false,true)
            };
            child=Process.Start(options);
            // Drain diagnostics without buffering arbitrary lines in memory.
            var errors=child.StandardError;
            Task.Run(()=>{
                try { var buffer=new char[2048]; while(errors.Read(buffer,0,buffer.Length)>0) { } }
                catch(IOException) { } catch(ObjectDisposedException) { }
            });
            return child;
        }
    }
    string Exchange(string line) {
        var process=Start();
        var bytes=Encoding.UTF8.GetBytes(line+"\n");
        var input=process.StandardInput.BaseStream;
        input.Write(bytes,0,bytes.Length);
        input.Flush();
        var output=process.StandardOutput;
        var result=new StringBuilder();
        while(result.Length<65536) {
            int c=output.Read();
            if(c<0) throw new EndOfStreamException();
            if(c=='\n') return result.ToString();
            result.Append((char)c);
        }
        throw new InvalidDataException("oversize");
    }
    internal Dictionary<string,object> Ask(Position board,Dictionary<string,object> message) {
        // Leave time for a native rule batch, recovery and delivering an order.
        int deadline=board.Limit-Math.Min(1300,Math.Max(430,board.Limit/5));
        if(board.Used>=deadline) throw new TimeoutException();
        message["id"]=++id;
        message["protocol"]=1;
        message["budgetMs"]=deadline-board.Used;
        string line=json.Serialize(message);
        int left=deadline-board.Used;
        if(left<=0) throw new TimeoutException();
        var io=Task.Run(()=>Exchange(line));
        if(!io.Wait(left)) {
            io.ContinueWith(t=>t.Exception.Handle(e=>true),TaskContinuationOptions.OnlyOnFaulted);
            throw new TimeoutException();
        }
        var reply=json.DeserializeObject(io.Result) as Dictionary<string,object>;
        object p,n;
        if(reply==null || !reply.TryGetValue("protocol",out p) || !object.Equals(p,1) ||
           !reply.TryGetValue("id",out n) || !object.Equals(n,id)) throw new InvalidDataException("protocol");
        if(board.Used>=deadline) throw new TimeoutException();
        return reply;
    }
    internal void Reset() {
        lock(gate) {
            if(child==null) return;
            try {
                if(!child.HasExited) child.Kill();
            } catch(InvalidOperationException) { }
            catch(System.ComponentModel.Win32Exception) { }
            finally { child.Dispose(); child=null; }
        }
    }
    public void Dispose() { lock(gate){ closed=true; Reset(); } }
}
