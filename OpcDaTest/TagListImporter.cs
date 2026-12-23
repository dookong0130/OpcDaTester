using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace OpcDaTest
{
    // JSON을 읽은 결과. ItemID는 정확한 대소문자를 유지하고 중복만 제거한다.
    internal sealed class TagImportResult
    {
        public readonly HashSet<string> ItemIds = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> ReadOnlyIds = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> DriverNames = new HashSet<string>(StringComparer.Ordinal);
        public string Format;
        public int GroupCount;
        public int SkippedGroups;
        public int SkippedEntries;
        public int ValidEntries;
    }

    internal static class TagListImporter
    {
        // 기본 JavaScriptSerializer 크기 제한을 높여 수천 개 IO 설정도 불러올 수 있게 한다.
        private const int MaxJsonChars = 32 * 1024 * 1024;

        public static TagImportResult Parse(string json)
        {
            var serializer = new JavaScriptSerializer { MaxJsonLength = MaxJsonChars };
            object root = serializer.DeserializeObject(json);
            var result = new TagImportResult();

            // 기존 형식: ["Channel.Device.TagA", "Channel.Device.TagB"]
            IList simple = root as IList;
            if (simple != null)
            {
                result.Format = "ItemID 배열";
                foreach (object value in simple)
                {
                    AddItem(result, value as string, false);
                }
            }
            else
            {
                // IO 설정 형식: { "IOS": [{ "groupkey": "...", "iodata": [...] }] }
                // 실제 OPC 주소는 IOName이나 그룹명이 아닌 IOProperty.indriver.args[0]이다.
                IList groups = Get(root, "IOS") as IList;
                if (groups == null)
                {
                    throw new InvalidDataException("JSON 문자열 배열 또는 IOS 배열이 있는 IO 설정을 입력하세요.");
                }

                result.Format = "IOS / iodata";
                foreach (object group in groups)
                {
                    IList items = Get(group, "iodata") as IList;
                    if (items == null)
                    {
                        result.SkippedGroups++;
                        continue;
                    }
                    result.GroupCount++;

                    // 그룹이 여러 개여도 모든 그룹의 IO를 순회한다.
                    foreach (object item in items)
                    {
                        object property = Get(item, "IOProperty");
                        object driver = Get(property, "indriver");
                        IList args = Get(driver, "args") as IList;
                        string id = args != null && args.Count > 0 ? args[0] as string : null;
                        object readOnly = Get(property, "readOnly");

                        // readOnly=true인 주소는 Write 보호 목록에도 넣는다.
                        if (AddItem(result, id, readOnly is bool && (bool)readOnly))
                        {
                            string name = Get(driver, "name") as string;
                            result.DriverNames.Add(string.IsNullOrWhiteSpace(name)
                                ? "(미지정)" : name.Trim());
                        }
                    }
                }
            }

            if (result.ItemIds.Count == 0)
            {
                throw new InvalidDataException("유효한 OPC ItemID가 없습니다. IO 설정에서는 indriver.args[0]을 확인하세요.");
            }
            return result;
        }

        // JSON에 없는 필드 또는 잘못된 타입은 null로 처리한다.
        private static object Get(object node, string key)
        {
            var map = node as IDictionary<string, object>;
            object value;
            return map != null && map.TryGetValue(key, out value) ? value : null;
        }

        private static bool AddItem(TagImportResult result, string id, bool readOnly)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                result.SkippedEntries++;
                return false;
            }
            id = id.Trim();
            result.ItemIds.Add(id);
            result.ValidEntries++;
            if (readOnly)
            {
                result.ReadOnlyIds.Add(id);
            }
            return true;
        }
    }
}
