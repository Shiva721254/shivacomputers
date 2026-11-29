"""Offline failure injection: no Docker daemon or external writes."""
import io
import json
import subprocess
import tarfile
import unittest
from pathlib import Path
from unittest.mock import Mock, patch
import hardened_verifier as v


class FailureTests(unittest.TestCase):
    def run_stub(self):
        run = object.__new__(v.DockerRun)
        run.path, run.version = Path('.'), '8.2'
        run.volume, run.volume_created = 'owned-volume', True
        run.containers = ['owned-container']
        return run

    def test_launch_failure_retained(self):
        with patch.object(v.subprocess, 'run', side_effect=FileNotFoundError('docker missing')):
            result = v.execute_docker(['version'], None)
        self.assertEqual(result.returncode, 127)
        self.assertIn(b'docker missing', result.stderr)

    def test_timeout_preserves_both_streams(self):
        error = subprocess.TimeoutExpired('docker', 1, output=b'partial out', stderr=b'partial err')
        with patch.object(v.subprocess, 'run', side_effect=error):
            result = v.execute_docker(['start'], None)
        self.assertEqual(result.returncode, 124)
        self.assertEqual(result.stdout, b'partial out')
        self.assertIn(b'partial err', result.stderr)

    def test_discovery_failure_still_attempts_known_cleanup(self):
        run = self.run_stub()
        run.command = Mock(side_effect=RuntimeError('discovery unavailable'))
        run.cleanup_containers, run.cleanup_volume = Mock(), Mock()
        with patch.object(v, 'write_json') as output:
            with self.assertRaises(RuntimeError):
                run.cleanup()
        run.cleanup_containers.assert_called_once()
        run.cleanup_volume.assert_called_once()
        self.assertFalse(output.call_args.args[1]['passed'])

    def test_unowned_container_never_removed(self):
        run = self.run_stub()
        run.verify_owned = Mock(side_effect=RuntimeError('unowned'))
        run.command = Mock()
        errors = []
        run.cleanup_containers(errors)
        run.command.assert_not_called()
        self.assertEqual(len(errors), 1)

    def test_null_labels_are_rejected(self):
        run = self.run_stub()
        run.command = Mock(return_value=subprocess.CompletedProcess([], 0, b'[{"Labels":null}]'))
        with self.assertRaisesRegex(RuntimeError, 'unowned'):
            run.verify_owned('volume', 'foreign')

    def test_collision_never_creates_or_deletes(self):
        run = self.run_stub()
        run.command = Mock(return_value=subprocess.CompletedProcess([], 0, b'owned-volume\n'))
        with self.assertRaisesRegex(RuntimeError, 'collision'):
            run.create_volume()
        self.assertEqual(run.command.call_count, 1)

    def test_residual_resources_fail_cleanup(self):
        run = self.run_stub()
        run.volume_created = False
        run.command = Mock(return_value=subprocess.CompletedProcess([], 0, b'residual\n'))
        errors = []
        run.cleanup_volume(errors)
        self.assertTrue(errors)

    def test_each_runtime_failure_cleans_up(self):
        for stage in ('create_volume', 'prepare', 'run_checks', 'collect_reports'):
            run = self.run_stub()
            run.create_volume = Mock()
            with patch.object(v, 'DockerRun', return_value=run), patch.object(v, 'finish_runtime') as finish:
                with patch.object(v, 'prepare'), patch.object(v, 'run_checks'), patch.object(v, 'collect_reports'):
                    target = run if stage == 'create_volume' else v
                    with patch.object(target, stage, side_effect=RuntimeError(stage)):
                        result = v.verify_runtime('8.2', b'', [])
                finish.assert_called_once_with(run, result)
                self.assertFalse(result['passed'])

    def test_collection_failure_does_not_skip_cleanup(self):
        run = self.run_stub()
        run.cleanup = Mock()
        with patch.object(v, 'collect_reports', side_effect=RuntimeError('collection failed')):
            with patch.object(Path, 'exists', return_value=False), patch.object(v, 'write_json'):
                record = {'passed': False}
                v.finish_runtime(run, record)
        run.cleanup.assert_called_once()
        self.assertIn('collectionError', record)

    def test_main_stops_at_first_runtime_failure(self):
        with patch.object(Path, 'mkdir'), patch.object(v, 'write_json'), patch('sys.stdout', io.StringIO()):
            with patch.object(v, 'source_entries', return_value=[]), patch.object(v, 'verify_submission'):
                with patch.object(v, 'seed_tar'), patch.object(v, 'verify_runtime', return_value={'passed': False}) as runtime:
                    self.assertEqual(v.main(), 1)
        self.assertEqual(runtime.call_count, 1)

    def test_secret_redaction(self):
        value = v.sanitized('password=hunter2 api_key=abc Authorization: Bearer private-token')
        for secret in ('hunter2', 'abc', 'private-token'):
            self.assertNotIn(secret, value)

    def test_forged_leaf_assertion_count_rejected(self):
        raw = (v.ROOT/'evidence/independent-linux-resumed/8.2/junit.xml').read_bytes()
        raw = raw.replace(b'assertions="4"', b'assertions="5"', 1)
        with self.assertRaisesRegex(RuntimeError, 'leaf assertion'):
            v.validate_junit(raw)

    def test_extra_root_suite_rejected(self):
        raw = (v.ROOT/'evidence/independent-linux-resumed/8.2/junit.xml').read_bytes()
        raw = raw.replace(b'</testsuites>', b'<testsuite/></testsuites>')
        with self.assertRaisesRegex(RuntimeError, 'root structure'):
            v.validate_junit(raw)

    def test_seed_preserves_exact_bytes_and_only_listed_paths(self):
        data = b'first\r\nsecond\n\x00last'
        with patch.object(v, 'bind_inventory', return_value=b'manifest'):
            raw = v.seed_tar([('sample.bin', 'oid', data)], b'probe')
        with tarfile.open(fileobj=io.BytesIO(raw)) as archive:
            self.assertEqual(archive.getnames(), ['app/sample.bin', 'source.sha256', 'posix_probe.php'])
            self.assertEqual(archive.extractfile('app/sample.bin').read(), data)
            self.assertEqual(archive.getmember('app/sample.bin').uid, 33)

    def test_launch_failure_is_written_before_raise(self):
        run = self.run_stub()
        run.path, run.counter, run.audit = Mock(), 0, []
        run.path.__truediv__ = Mock(return_value=Mock())
        result = subprocess.CompletedProcess([], 127, b'', b'launch failed')
        with patch.object(v, 'execute_docker', return_value=result), patch.object(v, 'write_json') as output:
            with self.assertRaises(RuntimeError):
                run.command(['version'])
        self.assertEqual(output.call_args.args[1][0]['exitCode'], 127)


if __name__ == '__main__':
    unittest.main(verbosity=2)
