using System;

namespace NeonRush.Core
{
    public enum SwipeDirection
    {
        None,
        Left,
        Right,
        Up,
        Down,
    }

    /// <summary>
    /// Turns a raw touch/mouse drag delta (pixels, screen space, Y up) into a
    /// gameplay intent. Pure and shared by touch and mouse so Editor testing
    /// with the mouse exercises the exact mobile input path.
    /// </summary>
    public static class SwipeClassifier
    {
        public const float DefaultThresholdPixels = 40f;

        public static SwipeDirection Classify(float deltaX, float deltaY,
                                              float thresholdPixels = DefaultThresholdPixels)
        {
            float absX = Math.Abs(deltaX);
            float absY = Math.Abs(deltaY);
            if (Math.Max(absX, absY) < thresholdPixels) return SwipeDirection.None;
            if (absX >= absY)
                return deltaX > 0f ? SwipeDirection.Right : SwipeDirection.Left;
            return deltaY > 0f ? SwipeDirection.Up : SwipeDirection.Down;
        }
    }
}
