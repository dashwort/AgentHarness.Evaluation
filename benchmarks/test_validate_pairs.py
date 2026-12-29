import unittest

from validate_pairs import alternate, compare, profile_flags


class ValidationTests(unittest.TestCase):
    def test_requires_known_flag_sets(self):
        self.assertEqual([], profile_flags("Limits: --tokens --context --seconds"))
        flags = profile_flags("Limits: --output --tool-chars --compact-at --compact-to")
        self.assertEqual(["--output", "2048", "--tool-chars", "1800"], flags[:4])
        with self.assertRaisesRegex(ValueError, "profile"):
            profile_flags("Limits: --output --tool-chars")

    def test_normalizes_only_known_legacy_fields(self):
        legacy = {"turns": 20, "actions": 32, "tokens": 60000, "cost": None, "seconds": 360,
                  "retries": 2, "repeats": 2, "context": 8192}
        modern = dict(legacy, output=2048, toolChars=1800, compactAt=85, compactTo=65)
        row = {"group": "core", "id": "one", "passed": True, "durationMs": 1, "metrics": {"actions": 1}}
        report = {"configuration": {"provider": "HttpModel"}, "taskVersion": "4", "suite": "core",
                  "model": "recorded", "limits": legacy, "rows": [row]}
        self.assertEqual(1, compare([report], [{**report, "limits": modern}])["all"]["pairs"])
        with self.assertRaisesRegex(ValueError, "limits"):
            compare([report], [{**report, "limits": dict(modern, output=4096)}])
        with self.assertRaisesRegex(ValueError, "taskVersion"):
            compare([report], [{**report, "limits": modern, "taskVersion": "5"}])
        with self.assertRaisesRegex(ValueError, "limits"):
            compare([report], [{**report, "limits": {**legacy, "output": 2048}}])

    def test_counterbalances_order(self):
        self.assertEqual(list(alternate(2)), [(1, "baseline"), (1, "candidate"),
                                             (2, "candidate"), (2, "baseline")])

    def test_rejects_mismatched_token_limits(self):
        report = {"configuration": {"provider": "HttpModel"}, "taskVersion": "v2",
                  "model": "recorded", "suite": "core", "limits": {"tokens": 60000}}
        with self.assertRaisesRegex(ValueError, "limits"):
            compare([report], [{**report, "limits": {"tokens": 163840}}])

    def test_separates_recovery_from_overall_repeated_trials(self):
        def report(duration, passed):
            row = {"group": "recovery", "id": "retry", "passed": passed,
                   "durationMs": duration, "metrics": {"actions": 2}}
            return {"configuration": {"provider": "HttpModel"}, "taskVersion": "v2",
                    "model": "recorded", "suite": "core", "limits": {"tokens": 60000}, "rows": [row]}

        result = compare([report(9, True), report(11, True)], [report(5, True), report(1, False)])
        self.assertEqual(result["all"]["pairedMedianDeltaMs"], -4)
        self.assertEqual(result["group:recovery"]["regressions"], ["retry#2"])
        self.assertEqual(result["all"]["pairs"], 2)


if __name__ == "__main__":
    unittest.main()
