using AstroDX.Runtime;
using UnityEngine;

namespace AstroDX.Tests
{
    // Controlled world-space samples for algorithm tests; never part of a player or native-hand proof.
    public sealed class InputFixtureSource : MonoBehaviour, IContactSource
    {
        public readonly ContactSample[] Samples = new ContactSample[2];
        public int Count;
        public InputContext Context { get; private set; }
        public ulong DirectHeldSensors => 0;
        public bool IsAvailable => true;
        public bool IsTracked => Count > 0;
        public string Status => "Controlled contact regression fixture";

        public void Configure(InputContext context) => Context = context;

        public int Collect(ContactSample[] destination, int offset)
        {
            int copied = Mathf.Min(Count, destination.Length - offset);
            for (int i = 0; i < copied; i++) destination[offset + i] = Samples[i];
            return copied;
        }
    }
}
