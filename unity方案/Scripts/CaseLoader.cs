// 读取 StreamingAssets/cases.json。Windows 单机版和编辑器里都能用。
// 归属：刘晨。挂在场景里一个空物体上（例如 GameRoot），由吴宣在 Inspector 里指定。
// 放在 Assets/_Project/Scripts/Data/ 下。

using System.IO;
using UnityEngine;

namespace Zhixing.Data
{
    public class CaseLoader : MonoBehaviour
    {
        [Tooltip("相对 StreamingAssets 的文件名")]
        public string fileName = "cases.json";

        private CaseList _cache;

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
                if (c.case_id == caseId) return c;
            }
            Debug.LogWarning("[CaseLoader] 没有这个案例：" + caseId);
            return null;
        }

        public CaseData First()
        {
            CaseList list = Load();
            return list == null ? null : list.cases[0];
        }
    }
}
