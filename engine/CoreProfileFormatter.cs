using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Formatters.Binary;

namespace JoyPro
{
    // The BinaryFormatter that writes a profile (.pr0file, the history's versions, the server's self-test).
    // A relation without extra binds (Relation.ExtraBinds, experimental multi-bind) is written exactly as before the
    // field existed: the same members in the same order with the same types, so a profile without them keeps its bytes
    // (old vs new engine, checked on a copy of a real profile) and every older JoyPro reads it as always. A relation with
    // extra binds gets the member too; an older JoyPro 2 skips it on reading (version tolerant serialization) and keeps
    // the main bind. The same for a relation's action without aircraft the load correction added (RelationItem.AutoAdded).
    internal static class ProfileFormatter
    {
        public static BinaryFormatter Writer()
        {
            SurrogateSelector selector = new SurrogateSelector();
            selector.AddSurrogate(typeof(Relation), new StreamingContext(StreamingContextStates.All), new OptionalMemberSurrogate(typeof(Relation), nameof(Relation.ExtraBinds), o => ((Relation)o).ExtraBinds != null && ((Relation)o).ExtraBinds.Count > 0));
            selector.AddSurrogate(typeof(RelationItem), new StreamingContext(StreamingContextStates.All), new OptionalMemberSurrogate(typeof(RelationItem), nameof(RelationItem.AutoAdded), o => ((RelationItem)o).AutoAdded != null && ((RelationItem)o).AutoAdded.Count > 0));
            return new BinaryFormatter
            {
                Binder = new LegacyJoyProSerializationBinder(),
                SurrogateSelector = selector
            };
        }

        public static BinaryFormatter Reader()
        {
            return new BinaryFormatter { Binder = new LegacyJoyProSerializationBinder() };
        }

        // Writes every member of the type, the optional one only where it holds something.
        private sealed class OptionalMemberSurrogate : ISerializationSurrogate
        {
            private readonly MemberInfo[] members;
            private readonly string optional;
            private readonly Func<object, bool> used;

            public OptionalMemberSurrogate(Type type, string optional, Func<object, bool> used)
            {
                members = FormatterServices.GetSerializableMembers(type, new StreamingContext(StreamingContextStates.All));
                this.optional = optional;
                this.used = used;
            }

            public void GetObjectData(object obj, SerializationInfo info, StreamingContext context)
            {
                object[] values = FormatterServices.GetObjectData(obj, members);
                bool writeOptional = used(obj);
                for (int i = 0; i < members.Length; i++)
                {
                    FieldInfo field = (FieldInfo)members[i];
                    if (!writeOptional && field.Name == optional)
                        continue;
                    info.AddValue(field.Name, values[i], field.FieldType);
                }
            }

            // Never used: profiles are read without the surrogate (Reader).
            public object SetObjectData(object obj, SerializationInfo info, StreamingContext context, ISurrogateSelector selector)
            {
                throw new NotSupportedException();
            }
        }
    }
}
