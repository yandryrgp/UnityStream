using System;

namespace UnityStream.Client
{
    /// <summary>Expone un método concreto al Centro de comandos de UnityStream.</summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
    public sealed class UnityStreamCommandAttribute : Attribute
    {
        public string Name { get; }
        public string Description { get; }

        public UnityStreamCommandAttribute(string name, string description = "")
        {
            Name = name;
            Description = description;
        }
    }
}
