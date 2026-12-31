using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;

namespace JoyPro.Engine
{
    // Writes a .vap ("VoiceAttack Profile Expanded as XML"): one key press per command. VoiceAttack reads it with .NET's XML
    // serializer: the elements must have this order, one out of order is ignored (docs/voice-commands.md "File format").
    internal static class VoiceAttackProfileWriter
    {
        // The version whose field order this is.
        internal const string FormatVersion = "2.1.8";
        private const string Nil = "\0nil";
        private static readonly string None = Guid.Empty.ToString("D");

        internal sealed class Command
        {
            public Guid Id;
            public string Phrase = string.Empty;
            public string Description = string.Empty;
            public string Category = string.Empty;
            public List<int> Keys = new List<int>();
            public double Seconds = 0.1;
            // From 1; 0: no button.
            public int Joystick;
            // From 0.
            public int Button;
        }

        public static byte[] Write(string name, IEnumerable<Command> commands)
        {
            using (MemoryStream output = new MemoryStream())
            {
                using (XmlWriter xml = XmlWriter.Create(output, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true, CheckCharacters = true }))
                {
                    xml.WriteStartDocument();
                    xml.WriteStartElement("Profile");
                    xml.WriteAttributeString("xmlns", "xsi", null, "http://www.w3.org/2001/XMLSchema-instance");
                    xml.WriteAttributeString("xmlns", "xsd", null, "http://www.w3.org/2001/XMLSchema");
                    Fields(xml, "HasMB", "false", "Id", Guid.NewGuid().ToString("D"), "Name", Text(name));
                    xml.WriteStartElement("Commands");
                    foreach (Command command in commands)
                        WriteCommand(xml, command);
                    xml.WriteEndElement();
                    Fields(xml, "OverrideGlobal", "false", "GlobalHotkeyIndex", "0", "GlobalHotkeyEnabled", "false", "GlobalHotkeyValue", "0", "GlobalHotkeyShift", "0", "GlobalHotkeyAlt", "0",
                        "GlobalHotkeyCtrl", "0", "GlobalHotkeyWin", "0", "GlobalHotkeyPassThru", "false", "OverrideMouse", "false", "MouseIndex", "0", "OverrideStop", "false",
                        "StopCommandHotkeyEnabled", "false", "StopCommandHotkeyValue", "0", "StopCommandHotkeyShift", "0", "StopCommandHotkeyAlt", "0", "StopCommandHotkeyCtrl", "0",
                        "StopCommandHotkeyWin", "0", "StopCommandHotkeyPassThru", "false", "DisableShortcuts", "false", "UseOverrideListening", "false", "OverrideJoystickGlobal", "false",
                        "GlobalJoystickIndex", "0", "GlobalJoystickButton", "0", "GlobalJoystickNumber", "0", "GlobalJoystickButton2", "0", "GlobalJoystickNumber2", "0", "ReferencedProfile", Nil,
                        "ExportVAVersion", FormatVersion, "ExportOSVersionMajor", "10", "ExportOSVersionMinor", "0", "OverrideConfidence", "false", "Confidence", "0", "CatchAllEnabled", "false",
                        "CatchAllId", Nil, "InitializeCommandEnabled", "false", "InitializeCommandId", Nil, "UseProcessOverride", "false", "ProcessOverrideAciveWindow", "true",
                        "DictationCommandEnabled", "false", "DictationCommandId", Nil, "EnableProfileSwitch", "false", "CategoryGroups", string.Empty, "GroupCategory", "false", "LastEditedCommand", None,
                        "IS", "0", "IO", "0", "IP", "0", "BE", "0", "UnloadCommandEnabled", "false", "UnloadCommandId", Nil, "BlockExternal", "false", "AuthorID", Nil, "ProductID", Nil,
                        "CR", "0", "InternalID", Nil, "PR", "0", "CO", "0", "OP", "0", "CV", "0", "PD", "0", "PE", "0", "ExecOnRecognizedEnabled", "false", "ExecOnRecognizedId", Nil,
                        "ExecOnRecognizedRejected", "false", "ExcludeGlobalProfiles", "false", "DisableAdvancedTTS", "false", "RPR", "0", "Deleted", "false");
                    xml.WriteEndElement();
                    xml.WriteEndDocument();
                }
                return output.ToArray();
            }
        }

        private static void WriteCommand(XmlWriter xml, Command command)
        {
            string id = command.Id.ToString("D"), step = Guid.NewGuid().ToString("D");
            bool button = command.Joystick > 0;
            xml.WriteStartElement("Command");
            Fields(xml, "Referrer", Nil, "ExecType", "3", "Confidence", "0", "PrefixActionCount", "0", "IsDynamicallyCreated", "false", "TargetProcessSet", "false", "TargetProcessType", "0",
                "TargetProcessLevel", "0", "CompareType", "0", "ExecFromWildcard", "false", "IsSubCommand", "false", "IsOverride", "false", "BaseId", id, "OriginId", None, "SessionEnabled", "true",
                "DoubleTapInvoked", "false", "SingleTapDelayedInvoked", "false", "LongTapInvoked", "false", "ShortTapDelayedInvoked", "false", "SleepFlag", "0", "Id", id, "CommandString", Text(command.Phrase));
            xml.WriteStartElement("ActionSequence");
            xml.WriteStartElement("CommandAction");
            Fields(xml, "PairingSet", "false", "PairingSetElse", "false", "Ordinal", "0", "ConditionMet", Nil, "IndentLevel", "0", "ConditionSkip", "false", "IsSuffixAction", "false", "DecimalTransient1", "0",
                "Id", step, "ActionType", "PressKey", "Duration", command.Seconds.ToString("0.###", CultureInfo.InvariantCulture), "Delay", "0");
            xml.WriteStartElement("KeyCodes");
            foreach (int key in command.Keys)
                xml.WriteElementString("unsignedShort", key.ToString(CultureInfo.InvariantCulture));
            xml.WriteEndElement();
            Fields(xml, "Context", string.Empty, "X", "0", "Y", "0", "Z", "0", "InputMode", "0", "ConditionPairing", "0", "ConditionGroup", "0", "ConditionStartOperator", "0", "ConditionStartValue", "0",
                "ConditionStartValueType", "0", "ConditionStartType", "0", "DecimalContext1", "0", "DecimalContext2", "0", "DateContext1", "0001-01-01T00:00:00", "DateContext2", "0001-01-01T00:00:00",
                "Disabled", "false", "RandomSounds", string.Empty, "ConditionExpressions", string.Empty, "IntegerContext1", "0", "IntegerContext2", "0");
            xml.WriteEndElement();
            xml.WriteEndElement();
            Fields(xml, "Async", "true", "Enabled", "true", "Description", Text(command.Description), "Category", Text(command.Category), "UseShortcut", "false", "keyValue", "0", "keyShift", "0", "keyAlt", "0",
                "keyCtrl", "0", "keyWin", "0", "keyPassthru", "true", "UseSpokenPhrase", "true", "onlyKeyUp", "false", "RepeatNumber", "2", "RepeatType", "0", "CommandType", "0", "SourceProfile", None,
                "UseConfidence", "false", "minimumConfidenceLevel", "0", "UseJoystick", button ? "true" : "false", "joystickNumber", command.Joystick.ToString(CultureInfo.InvariantCulture),
                "joystickButton", (button ? command.Button : 0).ToString(CultureInfo.InvariantCulture), "joystickNumber2", "0", "joystickButton2", button ? "-1" : "0", "joystickUp", "false",
                "KeepRepeating", "false", "UseProcessOverride", "false", "ProcessOverrideActiveWindow", "true", "LostFocusStop", "false", "PauseLostFocus", "false", "LostFocusBackCompat", "true", "UseMouse", "false",
                "Mouse1", "false", "Mouse2", "false", "Mouse3", "false", "Mouse4", "false", "Mouse5", "false", "Mouse6", "false", "Mouse7", "false", "Mouse8", "false", "Mouse9", "false", "MouseUpOnly", "false",
                "MousePassThru", "true", "joystickExclusive", "false", "lastEditedAction", step, "UseProfileProcessOverride", "false", "ProfileProcessOverrideActiveWindow", "false", "RepeatIfKeysDown", "false",
                "RepeatIfMouseDown", "false", "RepeatIfJoystickDown", "false", "AH", "0", "CL", "0", "HasMB", "false", "UseVariableHotkey", "false", "CLE", "0", "EX1", "false", "EX2", "false", "InternalId", Nil,
                "HasInput", "false", "HotkeyDoubleTapLevel", "0", "MouseDoubleTapLevel", "0", "JoystickDoubleTapLevel", "0", "HotkeyLongTapLevel", "0", "MouseLongTapLevel", "0", "JoystickLongTapLevel", "0",
                "AlwaysExec", "false", "ResourceBalance", "0", "PreventExec", "false", "ExternalEventsEnabled", "false", "ExcludeExecOnRecognized", "false", "UseVariableMouseShortcut", "false",
                "UseVariableJoystickShortcut", "false");
            xml.WriteEndElement();
        }

        private static void Fields(XmlWriter xml, params string[] pairs)
        {
            for (int i = 0; i < pairs.Length; i += 2)
            {
                xml.WriteStartElement(pairs[i]);
                if (pairs[i + 1] == Nil)
                    xml.WriteAttributeString("nil", "http://www.w3.org/2001/XMLSchema-instance", "true");
                else if (pairs[i + 1].Length > 0)
                    xml.WriteString(pairs[i + 1]);
                xml.WriteEndElement();
            }
        }

        // Characters XML cannot hold are left out (a name from a game's file may have any).
        internal static string Text(string text)
        {
            StringBuilder clean = new StringBuilder();
            string value = text ?? string.Empty;
            for (int i = 0; i < value.Length; i++)
            {
                if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                {
                    clean.Append(value[i]).Append(value[i + 1]);
                    i++;
                }
                else if (!char.IsSurrogate(value[i]) && !char.IsControl(value[i]) && XmlConvert.IsXmlChar(value[i]))
                    clean.Append(value[i]);
            }
            return clean.ToString();
        }
    }
}
