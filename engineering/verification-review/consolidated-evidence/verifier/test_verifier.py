"""Fault-injection checks for the independent acceptance and ownership gates."""
import copy
import json
import unittest
from pathlib import Path
from unittest.mock import patch
import hardened_verifier as verifier

class AcceptanceTests(unittest.TestCase):
    def setUp(self):
        self.junit = (verifier.ROOT/'evidence/independent-linux-resumed/8.2/junit.xml').read_bytes()
        self.probe = json.loads((verifier.ROOT/'evidence/independent-linux-resumed/8.2/posix-probe.json').read_text())

    def test_exact_junit_is_accepted(self):
        self.assertEqual(verifier.validate_junit(self.junit),verifier.EXPECTED_JUNIT)

    def test_each_wrong_count_is_rejected(self):
        for key,value in verifier.EXPECTED_JUNIT.items():
            changed = self.junit.replace(f'{key}="{value}"'.encode(),f'{key}="{value+1}"'.encode(),1)
            with self.assertRaises(RuntimeError):
                verifier.validate_junit(changed)

    def test_malformed_xml_is_rejected(self):
        with self.assertRaises(Exception):
            verifier.validate_junit(b'<testsuites>')

    def test_missing_false_or_string_probe_is_rejected(self):
        for key in verifier.REQUIRED_PROBES:
            for value in (None,False,'true'):
                changed = copy.deepcopy(self.probe)
                changed.pop(key) if value is None else changed.update({key:value})
                with self.assertRaises(RuntimeError):
                    verifier.validate_probe(json.dumps(changed))

    def test_wrong_uid_is_rejected(self):
        self.probe['runningUid'] = 0
        with self.assertRaises(RuntimeError):
            verifier.validate_probe(json.dumps(self.probe))

    def test_probe_is_accepted(self):
        self.assertEqual(verifier.validate_probe(json.dumps(self.probe)),self.probe)

    def test_unowned_resource_is_rejected(self):
        run = object.__new__(verifier.DockerRun)
        result = verifier.subprocess.CompletedProcess([],0,b'[{"Labels":{}}]',b'')
        with patch.object(run,'command',return_value=result):
            with self.assertRaises(RuntimeError):
                run.verify_owned('volume','unowned')

    def test_cleanup_error_overrides_success(self):
        run = object.__new__(verifier.DockerRun)
        run.volume_created, run.path = False, Path('.')
        record = {'passed':True}
        with patch.object(run,'cleanup',side_effect=RuntimeError('injected cleanup failure')):
            with patch.object(verifier,'write_json'):
                verifier.finish_runtime(run,record)
        self.assertFalse(record['passed'])
        self.assertFalse(record['cleanupPassed'])

if __name__ == '__main__':
    unittest.main(verbosity=2)
