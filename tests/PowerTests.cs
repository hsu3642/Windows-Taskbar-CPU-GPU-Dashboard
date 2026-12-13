using System;
using TaskbarTemps;

// Synthetic samples only. The suite never writes a Windows power policy.
static class PowerTests {
    static int checks;
    static void Check(bool ok,string name) {
        if(!ok)throw new Exception(name);
        checks++;
    }
    static void Idle(LoadPolicy p,int seconds) {
        for(int i=0;i<seconds;i++)p.Update(1000,10,40,false);
    }
    static void Main(){
        var p=new LoadPolicy();
        p.Update(999,80,100,false);
        Check(!p.Fast,"short sample");
        p.Update(1000,25,85,false);
        Check(!p.Fast,"upper boundaries");
        p.Update(1000,25.1,50,false);
        Check(p.Fast,"multi-core work");
        Idle(p,59);
        Check(p.Fast && p.LowMs==59000,"hold through 59 seconds");
        p.Update(1000,15,30,false);
        Check(p.LowMs==0 && p.Fast,"lower boundary restarts delay");
        Idle(p,60);
        Check(!p.Fast,"back to balanced");
        p.Update(1000,5,85.1,false);
        Check(p.Fast,"one busy performance thread");
        Idle(p,59);
        p.Update(1000,6,90,false);
        Check(p.LowMs==0 && p.Fast,"busy thread restarts delay");
        Idle(p,20);
        p.Update(70000,1,20,false);
        Check(p.LowMs==0 && p.Fast,"suspend gap");
        Idle(p,20);
        p.Update(1000,-1,-1,false);
        Check(p.LowMs==0 && p.Fast,"missing sample");
        p=new LoadPolicy();
        p.Update(0,-1,-1,true);
        Check(p.Fast,"game detected before first usage sample");
        Idle(p,59);
        p.Update(1000,1,1,true);
        Check(p.Fast && p.LowMs==0,"game still running");
        Idle(p,60);
        Check(!p.Fast,"game closed");
        Console.WriteLine("Power policy checks passed: "+checks);
    }
}
