using Movement;
using VContainer.Unity;

namespace CameraScripts
{
    /// <summary>Passes the player sprint state to the camera.</summary>
    public sealed class SprintCameraCoordinator : IPostTickable
    {
        private readonly CameraMotor cameraMotor;
        private readonly PlayerMovement movement;

        public SprintCameraCoordinator(CameraMotor cameraMotor, PlayerMovement movement)
        {
            this.cameraMotor = cameraMotor;
            this.movement = movement;
        }

        public void PostTick()
        {
            cameraMotor.SetSprinting(movement.IsSprinting);
        }
    }
}
