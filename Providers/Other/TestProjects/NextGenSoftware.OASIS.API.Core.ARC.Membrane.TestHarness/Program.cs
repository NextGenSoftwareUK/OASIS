using NextGenSoftware.OASIS.API.Core.ARC.Membrane;
using System;

namespace NextGenSoftware.OASIS.API.Core.ARC.Membrane.TestHarness
{
    class Program
    {
        // PsyberManager has no ARC HUD renderer behind it, so each call must refuse loudly. The harness reports that state and exits 3
        // while it holds; once a renderer exists these calls return true and the harness exits 0.
        static int Main(string[] args)
        {
            var psyberManager = new PsyberManager();
            int notImplemented = 0;
            void Step(string name, Func<bool> call)
            {
                try { Console.WriteLine($"{name}: {call()}"); }
                catch (NotSupportedException e) { notImplemented++; Console.WriteLine($"{name}: NOT IMPLEMENTED - {e.Message}"); }
            }

            Step("DrawCircle", () => psyberManager.DrawCircle(10, 10, 5, 1, "#FF0000", 255));
            Step("DrawRect", () => psyberManager.DrawRect(0, 0, 10, 0, 10, 10, 0, 10, 1, "#00FF00", 255));
            Step("DrawPoints", () => psyberManager.DrawPoints(new float[] { 0, 5, 10 }, new float[] { 0, 10, 0 }, new float[] { 0, 0, 0 }, 1, "#0000FF", 255));
            Step("RenderText", () => psyberManager.RenderText(1, 1, 0, "OASIS", 1, "#FFFFFF", 255));
            return notImplemented == 0 ? 0 : 3;
        }
    }
}
