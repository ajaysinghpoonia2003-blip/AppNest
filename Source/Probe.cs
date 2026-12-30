using System.IO;
using System;
class Probe {
    static void Main(){
        File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"probe-result.txt"),"launched\n");
    }
}
