
using System;

namespace NextGenSoftware.OASIS.API.Core.ARC.Membrane
{
    public class PsyberManager
    {
        /// <summary>Every drawing call needs an ARC renderer (HUD surface) that does not exist yet, so none of them pretends to have drawn.</summary>
        private static NotSupportedException NotImplemented([System.Runtime.CompilerServices.CallerMemberName] string member = null) =>
            new NotSupportedException("PsyberManager." + member + " is not implemented: no ARC HUD renderer is wired in, so nothing can be drawn.");

        public bool Draw2DSpriteOnHUD(object sprite, float x, float y)
        {
            throw NotImplemented();
        }

        public bool Draw3DObjectOnHUD(object obj, float x, float y)
        {
            throw NotImplemented();
        }

        public bool DrawCircle(float x, float y, float radius, int thickness, string hexColour, int altha)
        {
            throw NotImplemented();
        }

        public bool DrawCircle(float x, float y, float radius, int thickness, int red, int green, int blue, int altha)
        {
            throw NotImplemented();
        }

        public bool DrawRect(float topLeftX, float topLeftY, float topRightX, float topRightY, float bottomRightX, float bottomRightY, float bottomLeftX, float bottomLeftY, int thickness, string hexColour, int altha)
        {
            throw NotImplemented();
        }

        public bool DrawRect(float topLeftX, float topLeftY, float topRightX, float topRightY, float bottomRightX, float bottomRightY, float bottomLeftX, float bottomLeftY, int thickness, int red, int green, int blue, int altha)
        {
            throw NotImplemented();
        }

        public bool DrawPoints(float[] xPoints, float[] yPoints, float[] zPoints, int thickness, string hexColour, int altha)
        {
            throw NotImplemented();
        }

        // Can be used to create any shape such as triangle, etc
        public bool DrawPoints(float[] xPoints, float[] yPoints, float[] zPoints, int thickness, int red, int green, int blue, int altha)
        {
            throw NotImplemented();
        }

        public bool RenderText(float x, float y, float z, string text, int thickness, string hexColour, int altha)
        {
            throw NotImplemented();
        }

        public bool RenderText(float x, float y, float z, string text, int thickness, int red, int green, int blue, int altha)
        {
            throw NotImplemented();
        }
    }
}
