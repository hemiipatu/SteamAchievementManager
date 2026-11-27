/* Copyright (c) 2024 Rick (rick 'at' gibbed 'dot' us)
 *
 * This software is provided 'as-is', without any express or implied
 * warranty. In no event will the authors be held liable for any damages
 * arising from the use of this software.
 *
 * Permission is granted to anyone to use this software for any purpose,
 * including commercial applications, and to alter it and redistribute it
 * freely, subject to the following restrictions:
 *
 * 1. The origin of this software must not be misrepresented; you must not
 *    claim that you wrote the original software. If you use this software
 *    in a product, an acknowledgment in the product documentation would
 *    be appreciated but is not required.
 *
 * 2. Altered source versions must be plainly marked as such, and must not
 *    be misrepresented as being the original software.
 *
 * 3. This notice may not be removed or altered from any source
 *    distribution.
 */

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SAM.Game
{
    internal class KeyValue
    {
        private static readonly KeyValue _Invalid = new();
        public string Name = "<root>";
        public KeyValueType Type = KeyValueType.None;
        public object Value;
        public bool Valid;

        public List<KeyValue> Children = null;

        // Case-insensitive name lookup, built on first use. Children is only populated by the
        // parser, so the index never goes stale. First occurrence wins on duplicate names
        // (the previous SingleOrDefault scan threw on duplicates and was O(n) per lookup).
        private Dictionary<string, KeyValue> _ChildIndex;

        public KeyValue this[string key]
        {
            get
            {
                if (this.Children == null || key == null)
                {
                    return _Invalid;
                }

                if (this._ChildIndex == null)
                {
                    var index = new Dictionary<string, KeyValue>(this.Children.Count, StringComparer.OrdinalIgnoreCase);
                    foreach (var child in this.Children)
                    {
                        if (child.Name != null && index.ContainsKey(child.Name) == false)
                        {
                            index.Add(child.Name, child);
                        }
                    }
                    this._ChildIndex = index;
                }

                return this._ChildIndex.TryGetValue(key, out var result) == true ? result : _Invalid;
            }
        }

        public string AsString(string defaultValue)
        {
            if (this.Valid == false)
            {
                return defaultValue;
            }

            if (this.Value == null)
            {
                return defaultValue;
            }

            return this.Value.ToString();
        }

        public int AsInteger(int defaultValue)
        {
            if (this.Valid == false)
            {
                return defaultValue;
            }

            switch (this.Type)
            {
                case KeyValueType.String:
                case KeyValueType.WideString:
                {
                    return int.TryParse((string)this.Value, out int value) == false
                        ? defaultValue
                        : value;
                }

                case KeyValueType.Int32:
                {
                    return (int)this.Value;
                }

                case KeyValueType.Float32:
                {
                    return (int)((float)this.Value);
                }

                case KeyValueType.UInt64:
                {
                    return (int)((ulong)this.Value & 0xFFFFFFFF);
                }
            }

            return defaultValue;
        }

        public float AsFloat(float defaultValue)
        {
            if (this.Valid == false)
            {
                return defaultValue;
            }

            switch (this.Type)
            {
                case KeyValueType.String:
                case KeyValueType.WideString:
                {
                    return float.TryParse((string)this.Value, out float value) == false
                        ? defaultValue
                        : value;
                }

                case KeyValueType.Int32:
                {
                    return (int)this.Value;
                }

                case KeyValueType.Float32:
                {
                    return (float)this.Value;
                }

                case KeyValueType.UInt64:
                {
                    return (ulong)this.Value & 0xFFFFFFFF;
                }
            }

            return defaultValue;
        }

        public bool AsBoolean(bool defaultValue)
        {
            if (this.Valid == false)
            {
                return defaultValue;
            }

            switch (this.Type)
            {
                case KeyValueType.String:
                case KeyValueType.WideString:
                {
                    return int.TryParse((string)this.Value, out int value) == false
                        ? defaultValue
                        : value != 0;
                }

                case KeyValueType.Int32:
                {
                    return ((int)this.Value) != 0;
                }

                case KeyValueType.Float32:
                {
                    return ((int)((float)this.Value)) != 0;
                }

                case KeyValueType.UInt64:
                {
                    return ((ulong)this.Value) != 0;
                }
            }

            return defaultValue;
        }

        public override string ToString()
        {
            if (this.Valid == false)
            {
                return "<invalid>";
            }

            if (this.Type == KeyValueType.None)
            {
                return this.Name;
            }

            return $"{this.Name} = {this.Value}";
        }

        public static KeyValue LoadAsBinary(string path)
        {
            if (File.Exists(path) == false)
            {
                return null;
            }

            byte[] data;
            try
            {
                using (var input = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    data = new byte[input.Length];
                    int offset = 0;
                    while (offset < data.Length)
                    {
                        int read = input.Read(data, offset, data.Length - offset);
                        if (read <= 0)
                        {
                            return null;
                        }
                        offset += read;
                    }
                }
            }
            catch (Exception)
            {
                return null;
            }

            KeyValue kv = new();
            return kv.ReadAsBinary(data) == true ? kv : null;
        }

        public bool ReadAsBinary(Stream input)
        {
            using (MemoryStream buffer = new())
            {
                input.CopyTo(buffer);
                return this.ReadAsBinary(buffer.ToArray());
            }
        }

        // Parses the whole buffer in memory; the old Stream-based reader issued a Read call and a
        // string decode for every single byte of every name/value.
        public bool ReadAsBinary(byte[] data)
        {
            try
            {
                int position = 0;
                this.ReadChildren(data, ref position);
                return position == data.Length;
            }
            catch (Exception e) when (e is FormatException || e is ArgumentException || e is IndexOutOfRangeException)
            {
                return false;
            }
        }

        private void ReadChildren(byte[] data, ref int position)
        {
            this.Children = new();
            while (true)
            {
                if (position >= data.Length)
                {
                    throw new FormatException("unexpected end of data");
                }

                var type = (KeyValueType)data[position++];
                if (type == KeyValueType.End)
                {
                    break;
                }

                KeyValue current = new()
                {
                    Type = type,
                    Name = ReadString(data, ref position),
                };

                switch (type)
                {
                    case KeyValueType.None:
                    {
                        current.ReadChildren(data, ref position);
                        break;
                    }

                    case KeyValueType.String:
                    {
                        current.Valid = true;
                        current.Value = ReadString(data, ref position);
                        break;
                    }

                    case KeyValueType.WideString:
                    {
                        throw new FormatException("wstring is unsupported");
                    }

                    case KeyValueType.Int32:
                    {
                        current.Valid = true;
                        current.Value = BitConverter.ToInt32(Take(data, ref position, 4), position - 4);
                        break;
                    }

                    case KeyValueType.UInt64:
                    {
                        current.Valid = true;
                        current.Value = BitConverter.ToUInt64(Take(data, ref position, 8), position - 8);
                        break;
                    }

                    case KeyValueType.Float32:
                    {
                        current.Valid = true;
                        current.Value = BitConverter.ToSingle(Take(data, ref position, 4), position - 4);
                        break;
                    }

                    case KeyValueType.Color:
                    case KeyValueType.Pointer:
                    {
                        current.Valid = true;
                        current.Value = BitConverter.ToUInt32(Take(data, ref position, 4), position - 4);
                        break;
                    }

                    default:
                    {
                        throw new FormatException();
                    }
                }

                if (position >= data.Length)
                {
                    throw new FormatException();
                }

                this.Children.Add(current);
            }

            this.Valid = true;
        }

        private static byte[] Take(byte[] data, ref int position, int count)
        {
            if (data.Length - position < count)
            {
                throw new FormatException("unexpected end of data");
            }
            position += count;
            return data;
        }

        private static string ReadString(byte[] data, ref int position)
        {
            int end = Array.IndexOf(data, (byte)0, position);
            if (end < 0)
            {
                throw new FormatException("unterminated string");
            }

            string value = end == position ? "" : Encoding.UTF8.GetString(data, position, end - position);
            position = end + 1;
            return value;
        }
    }
}
