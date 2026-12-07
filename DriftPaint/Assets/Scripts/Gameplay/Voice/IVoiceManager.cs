using UnityEngine;

namespace DriftPaint.Net
{
    public interface IVoiceManager
    {
        void RegisterRemoteCar(GameObject car);
        void UnregisterRemoteCar(GameObject car);
    }
}
