using System;

namespace JoyPro.Engine
{
    // The text of an error the user reads: a refused write (Controlled folder access, no permission, a full or missing
    // drive) becomes a plain sentence with what helps, and the "[engine-write-blocked]" line for the app's folder
    // question (JoyProLocations.ErrorText); any other error keeps its own message.
    internal static class WriteProblems
    {
        public static string Text(Exception ex)
        {
            return global::JoyPro.Logging.JoyProLocations.ErrorText(ex);
        }
    }
}
