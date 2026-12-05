// 读取 StreamingAssets/cases.json。Windows 单机版和编辑器里都能用。
// 归属：刘晨。挂在场景里一个空物体上（例如 GameRoot），由吴宣在 Inspector 里指定。
// 放在 Assets/_Project/Scripts/Data/ 下。

using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Zhixing.Data
{
    public class CaseLoader : MonoBehaviour
    {
        [Tooltip("相对 StreamingAssets 的文件名")]
        public string fileName = "cases.json";

        private CaseList _cache;
        private static readonly string[] Positions = { "1L", "1R", "2L", "2R" };

        public CaseList Load()
        {
            if (_cache != null) return _cache;

            string path = Path.Combine(Application.streamingAssetsPath, fileName);
            if (!File.Exists(path))
            {
                Debug.LogError("[CaseLoader] 找不到案例文件：" + path);
                return null;
            }

            string json = File.ReadAllText(path, System.Text.Encoding.UTF8);
            _cache = JsonUtility.FromJson<CaseList>(json);

            if (_cache == null || _cache.cases == null || _cache.cases.Length == 0)
            {
                Debug.LogError("[CaseLoader] cases.json 解析失败或没有案例");
                return null;
            }

            Debug.Log("[CaseLoader] 载入 " + _cache.cases.Length + " 个案例");
            return _cache;
        }

        public CaseData Find(string caseId)
        {
            CaseList list = Load();
            if (list == null) return null;
            foreach (CaseData c in list.cases)
            {
                if (c != null && c.case_id == caseId) return c;
            }
            Debug.LogWarning("[CaseLoader] 没有这个案例：" + caseId);
            return null;
        }

        public CaseData[] LoadActiveCases()
        {
            var list = Load();
            if (list == null) return null;
            if (list.scenario == null) return list.cases;
            var bindings = list.scenario.bindings;
            if (bindings == null || bindings.Length != Positions.Length)
            {
                Debug.LogError("[CaseLoader] 场次必须绑定四个轴箱");
                return null;
            }

            var positions = new HashSet<string>();
            var result = new CaseData[bindings.Length];
            for (int i = 0; i < bindings.Length; i++)
            {
                var binding = bindings[i];
                if (binding == null || Array.IndexOf(Positions, binding.position) < 0
                    || !positions.Add(binding.position) || string.IsNullOrEmpty(binding.case_id))
                {
                    Debug.LogError("[CaseLoader] 场次轴箱绑定重复或缺少位置、案例");
                    return null;
                }
                var data = Find(binding.case_id);
                if (data == null || data.position != binding.position)
                {
                    Debug.LogError("[CaseLoader] 场次位置与案例不匹配：" + binding.position + " / " + binding.case_id);
                    return null;
                }
                result[i] = data;
            }
            return result;
        }

        public CaseData First()
        {
            CaseList list = Load();
            return list == null ? null : list.cases[0];
        }
    }
}
