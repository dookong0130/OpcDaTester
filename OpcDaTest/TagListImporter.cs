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
        public readonly Dictionary<string, string> DisplayNames = new Dictionary<string, string>(StringComparer.Ordinal);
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

        /// <summary>JSON에서 태그 주소와 읽기 전용 목록을 추출한다.</summary>
        /// <param name="json">태그 배열 또는 IO 설정 문자열</param>
        /// <param name="deviceName">가져오는 주소 앞에 붙일 선택적 장치 경로</param>
        /// <returns>장치 경로가 반영된 태그 및 가져오기 통계</returns>
        public static TagImportResult Parse(string json, string deviceName = null)
        {
            string prefix = (deviceName ?? string.Empty).Trim().TrimEnd('.');
            if (prefix.Length > 0)
            {
                prefix += ".";
            }
            var serializer = new JavaScriptSerializer { MaxJsonLength = MaxJsonChars };
            object root = serializer.DeserializeObject(NormalizeTrailingCommas(json));
            var result = new TagImportResult();

            // 기존 형식: ["Channel.Device.TagA", "Channel.Device.TagB"]
            IList simple = root as IList;
            if (simple != null)
            {
                result.Format = "ItemID 배열";
                foreach (object value in simple)
                {
                    AddItem(result, value as string, false, prefix);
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
                        if (AddItem(result, id, readOnly is bool && (bool)readOnly, prefix))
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

        /// <summary>문자열 밖에서 배열과 객체의 마지막 쉼표만 공백으로 바꾼다.</summary>
        /// <param name="json">파일에서 읽은 원본 JSON 문자열</param>
        /// <returns>문자 위치를 유지한 JSON 또는 보정이 필요 없는 원본</returns>
        private static string NormalizeTrailingCommas(string json)
        {
            if (string.IsNullOrEmpty(json) || json.Length > MaxJsonChars)
            {
                return json;
            }

            char[] corrected = null;
            char quote = '\0';
            char previous = '\0';
            for (int i = 0; i < json.Length; i++)
            {
                char current = json[i];
                if (quote != '\0')
                {
                    // 이스케이프된 따옴표와 역슬래시는 문자열 경계로 해석하지 않는다.
                    if (current == '\\')
                    {
                        i++;
                    }
                    else if (current == quote)
                    {
                        quote = '\0';
                    }
                    continue;
                }

                if (char.IsWhiteSpace(current))
                {
                    continue;
                }
                if (current == '"' || current == '\'')
                {
                    quote = current;
                }
                else if (current == ',' && previous != ',' && previous != '[' &&
                         previous != '{' && previous != ':' && previous != '\0')
                {
                    int next = i + 1;
                    while (next < json.Length && char.IsWhiteSpace(json[next]))
                    {
                        next++;
                    }

                    if (next < json.Length && (json[next] == ']' || json[next] == '}'))
                    {
                        if (corrected == null)
                        {
                            corrected = json.ToCharArray();
                        }
                        corrected[i] = ' ';
                    }
                }
                previous = current;
            }
            return corrected == null ? json : new string(corrected);
        }

        // JSON에 없는 필드 또는 잘못된 타입은 null로 처리한다.
        private static object Get(object node, string key)
        {
            var map = node as IDictionary<string, object>;
            object value;
            return map != null && map.TryGetValue(key, out value) ? value : null;
        }

        // 중복 제거와 쓰기 보호에 동일한 최종 주소를 사용한다.
        private static bool AddItem(TagImportResult result, string id, bool readOnly, string prefix)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                result.SkippedEntries++;
                return false;
            }
            id = id.Trim();
            if (prefix.Length > 0)
            {
                if (!id.StartsWith(prefix, StringComparison.Ordinal))
                {
                    id = prefix + id;
                }
                // 태그 이름 자체에 포함된 점은 그대로 유지한다.
                if (id.Length > prefix.Length)
                {
                    result.DisplayNames[id] = id.Substring(prefix.Length);
                }
            }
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
