using System;

namespace EmpireAtWar.Editor.ContentCreation
{
    /// <summary>The inputs cannot make new content. Thrown before anything is created; the message is for the user.</summary>
    public sealed class ContentCreationException : Exception
    {
        public ContentCreationException(string message) : base(message)
        {
        }
    }
}
