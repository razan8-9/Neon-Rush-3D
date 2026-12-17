using System;

namespace NeonRush.Core
{
    public enum VerticalState
    {
        Grounded,
        Jumping,
        Sliding,
    }

    /// <summary>
    /// Pure jump/slide state machine with simple ballistic physics.
    /// The Unity layer feeds it delta-time and input intents, then applies
    /// Height / IsSliding to the player transform. Keeping the rules here
    /// means "can I jump mid-slide?" is answered (and tested) in one place.
    /// </summary>
    public sealed class PlayerMotion
    {
        public VerticalState State { get; private set; } = VerticalState.Grounded;
        /// <summary>Feet height above the track, in metres.</summary>
        public float Height { get; private set; }
        private float _verticalVelocity;
        private float _slideTimeLeft;

        public bool IsSliding { get { return State == VerticalState.Sliding; } }
        public bool IsAirborne { get { return State == VerticalState.Jumping; } }

        /// <summary>Start a jump. Allowed from the ground or out of a slide
        /// (slide-cancel), never as a double jump.</summary>
        public bool TryJump()
        {
            if (State == VerticalState.Jumping) return false;
            State = VerticalState.Jumping;
            _verticalVelocity = RunnerTuning.JumpVelocity;
            _slideTimeLeft = 0f;
            return true;
        }

        /// <summary>Start a slide. In the air this slams the player down first
        /// (fast-fall into slide), a standard runner feel trick.</summary>
        public bool TrySlide()
        {
            if (State == VerticalState.Sliding)
            {
                _slideTimeLeft = RunnerTuning.SlideDuration; // refresh
                return true;
            }
            if (State == VerticalState.Jumping)
            {
                _verticalVelocity = Math.Min(_verticalVelocity, -14f);
                // Land into the slide: remember the intent via a pending timer
                // that starts counting once grounded (see Step).
                _slideTimeLeft = RunnerTuning.SlideDuration;
                return true;
            }
            State = VerticalState.Sliding;
            _slideTimeLeft = RunnerTuning.SlideDuration;
            return true;
        }

        public void Step(float deltaTime)
        {
            if (deltaTime <= 0f) return;

            if (State == VerticalState.Jumping)
            {
                _verticalVelocity += RunnerTuning.Gravity * deltaTime;
                Height += _verticalVelocity * deltaTime;
                if (Height <= 0f)
                {
                    Height = 0f;
                    _verticalVelocity = 0f;
                    State = _slideTimeLeft > 0f
                        ? VerticalState.Sliding
                        : VerticalState.Grounded;
                }
            }
            else if (State == VerticalState.Sliding)
            {
                _slideTimeLeft -= deltaTime;
                if (_slideTimeLeft <= 0f)
                {
                    _slideTimeLeft = 0f;
                    State = VerticalState.Grounded;
                }
            }
        }

        public void Reset()
        {
            State = VerticalState.Grounded;
            Height = 0f;
            _verticalVelocity = 0f;
            _slideTimeLeft = 0f;
        }
    }
}
