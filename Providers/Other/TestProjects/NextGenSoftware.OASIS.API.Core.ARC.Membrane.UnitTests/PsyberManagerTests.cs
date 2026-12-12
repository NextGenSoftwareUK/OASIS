using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Core.ARC.Membrane.UnitTests
{
    /// <summary>PsyberManager has no renderer, so every call must refuse instead of claiming to have drawn. Signed: Tess (Claude).</summary>
    [TestClass]
    public class PsyberManagerTests
    {
        private static void Refuses(string member, Func<bool> call)
        {
            var error = Assert.ThrowsException<NotSupportedException>(() => call());
            StringAssert.Contains(error.Message, "PsyberManager." + member);
            StringAssert.Contains(error.Message, "not implemented");
        }

        [TestMethod]
        public void EveryDrawingCall_RefusesWithItsOwnName()
        {
            var m = new PsyberManager();
            var xs = new float[] { 0, 1 };
            Refuses("Draw2DSpriteOnHUD", () => m.Draw2DSpriteOnHUD(new object(), 1, 2));
            Refuses("Draw3DObjectOnHUD", () => m.Draw3DObjectOnHUD(new object(), 1, 2));
            Refuses("DrawCircle", () => m.DrawCircle(1, 2, 3, 1, "#FFFFFF", 255));
            Refuses("DrawCircle", () => m.DrawCircle(1, 2, 3, 1, 1, 2, 3, 255));
            Refuses("DrawRect", () => m.DrawRect(0, 0, 1, 0, 1, 1, 0, 1, 1, "#FFFFFF", 255));
            Refuses("DrawRect", () => m.DrawRect(0, 0, 1, 0, 1, 1, 0, 1, 1, 1, 2, 3, 255));
            Refuses("DrawPoints", () => m.DrawPoints(xs, xs, xs, 1, "#FFFFFF", 255));
            Refuses("DrawPoints", () => m.DrawPoints(xs, xs, xs, 1, 1, 2, 3, 255));
            Refuses("RenderText", () => m.RenderText(0, 0, 0, "t", 1, "#FFFFFF", 255));
            Refuses("RenderText", () => m.RenderText(0, 0, 0, "t", 1, 1, 2, 3, 255));
        }
    }
}
