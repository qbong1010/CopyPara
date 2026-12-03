using System;
using System.Collections.Generic;
using System.Windows.Forms;
namespace ProjectExplorer
{
    // Shell Initialize/Browse can pump the STA's messages. A reentrant Close or
    // Dispose must not release their RCW or destroy its ancestor window on-stack.
    internal static class ShellCallLifetime
    {
        [ThreadStatic]static int depth;
        [ThreadStatic]static Queue<Action> pending;
        [ThreadStatic]static Timer idle;
        internal static int Depth{get{return depth;}}
        internal static int DeferredActions;
        sealed class Lease:IDisposable{bool ended;internal Lease(){depth++;}public void Dispose(){if(ended)return;ended=true;depth--;}}
        internal static IDisposable Enter(){return new Lease();}
        internal static void WhenIdle(Action action)
        {
            if(pending==null)pending=new Queue<Action>();pending.Enqueue(action);DeferredActions++;
            if(idle!=null)return;idle=new Timer{Interval=25};idle.Tick+=delegate{if(depth>0)return;var timer=idle;idle=null;timer.Stop();timer.Dispose();var work=pending.ToArray();pending.Clear();foreach(var item in work)item();};idle.Start();
        }
    }
}
