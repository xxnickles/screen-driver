using ScreenDriver.Controller.Commands;

namespace ScreenDriver.Controller.Static;

/// <summary>
/// Convenience methods for submitting typed commands to a ScreenController.
/// </summary>
public static class ScreenControllerExtensions
{
    extension(ScreenController controller)
    {
        public void FillScreen(byte r, byte g, byte b)
            => controller.EnqueueCommand(new FillScreenCommand(r, g, b));
    }
}