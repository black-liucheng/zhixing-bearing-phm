from concurrent.futures import ThreadPoolExecutor
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch
from uuid import uuid4
from scenario.sessions import ScenarioSessions, ScenarioError
from scenario.registry import POSITIONS, load_registry
from scenario.reviews import REQUIRED_STEPS
from scenario.practice import PARTS, RETURN


class Exercises(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.reg = load_registry(Path(__file__).resolve().parents[1]/"data")

    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.path = Path(temp.name)
        self.s = ScenarioSessions(self.reg, order_dir=self.path/"orders")
        self.sid = self.s.create(dict(mode="balanced", seed=20261211, positions=list(POSITIONS))).session_id
        self.base = dict(session_id=self.sid, position="2L")
        for p in ("2L", "1R"):
            self.s.record_diagnosis(self.sid, p, dict(request_id=p, label_pred="normal", confidence=.2,
                probs={}, features={}, model_version="demo", preprocess_version="demo",
                case_library_version="demo", policy_version="demo"))
        self.ins = self.snap()["inspection_id"]

    def snap(self):
        return self.s.review("start", self.base)

    def req(self, op, part="desk", **kw):
        body = dict(self.base, inspection_id=self.ins, client_id=uuid4().hex,
                    expected_version=self.snap().get("practice",{}).get("version",0),
                    method="drag", op=op, part=part, target="home" if op=="fit" else part,
                    tool="socket" if part=="bolt" else "glove", x=0,y=0,z=0,piece=0)
        body.update(kw)
        return body

    def do(self, *args, **kwargs):
        return self.s.review("practice", self.req(*args, **kwargs))

    def reject(self,*a,**kw):
        old=self.snap()
        with self.assertRaises(ScenarioError):
            self.do(*a,**kw)
        self.assertEqual(old,self.snap())

    def open(self):
        self.do("start")
        self.reject("take","bolt",tool="glove")
        self.reject("take","cover")
        self.do("take","bolt")
        self.do("take","cover")
        self.reject("expand")
        self.do("section")
        self.do("expand")

    def test_correct_errors_resume_restore_lock(self):
        self.open()
        self.reject("take","outer",target="cage")
        self.reject("take","outer",position="1R")
        self.reject("record")
        self.reject("fit","cover")
        for part in PARTS:
            self.do("take",part)
            self.reject("take",part)
            self.do("inspect",part)
        self.do("mark","outer",x=.1)
        self.do("undo","outer")
        self.reject("record")
        self.do("take","outer",method="assist")
        self.do("record")
        self.reject("fit","inner")
        reveal=dict(self.base,inspection_id=self.ins,steps_completed=list(REQUIRED_STEPS),operator_finding="ball")
        with self.assertRaises(ScenarioError):
            self.s.review("reveal",reveal)
        for part in RETURN:
            snap=self.do("fit",part)
        self.assertEqual(snap["steps_completed"],list(REQUIRED_STEPS))
        self.assertEqual(snap["practice"]["tray"],[])
        self.assertTrue(snap["practice"]["assisted"])
        self.assertNotIn("label_true",snap)
        self.assertTrue(self.s.review("reveal",reveal)["operator_correct"])
        self.reject("undo","outer")
        self.reject("start")
        data=json.loads(next((self.path/"orders_practice").glob("*.json")).read_text(encoding="utf8"))
        self.assertEqual(len(data["actions"]),data["version"])
        self.assertEqual(data["marks"][0]["x"],.1)

    def test_lost_ack_double_click_and_version(self):
        self.do("start")
        req=self.req("take","bolt")
        with ThreadPoolExecutor(max_workers=3) as pool:
            replies=list(pool.map(lambda _:self.s.review("practice",req),range(3)))
        self.assertEqual([v["practice"]["version"] for v in replies],[2]*3)
        self.reject("take","cover",expected_version=1)
        self.do("take","cover")
        self.assertEqual(self.s.review("practice",req),self.snap())
        self.reject("section",client_id=req["client_id"])
        with self.assertRaises(ScenarioError):
            ScenarioSessions(self.reg).review("practice",req)

    def test_recovery_and_standard_path(self):
        self.open()
        self.do("take","outer")
        self.do("leave")
        self.reject("take","inner")
        for step in REQUIRED_STEPS[3:]:
            snap=self.s.review("step",dict(self.base,inspection_id=self.ins,step=step))
        self.assertEqual(snap["state"],"evidence_recorded")
        self.assertNotIn("practice",self.s.review("start",dict(self.base,position="1R")))

    def test_storage_failure_is_atomic(self):
        self.do("start")
        self.do("take","bolt")
        with patch.object(Path,"replace",side_effect=OSError("read-only")):
            self.reject("take","cover")
        self.assertEqual(self.snap()["steps_completed"],[])
        self.do("take","cover")
        self.assertEqual(self.snap()["steps_completed"],["open_cover"])
