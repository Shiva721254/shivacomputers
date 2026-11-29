"""Offline fault-injection suite; fixtures and results stay outside candidate source."""
import base64
import copy
import html
import importlib.util
import json
import subprocess
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
WORK = ROOT/'deployment-work'
SPEC = importlib.util.spec_from_file_location('smoke', WORK/'scripts/verify-production-smoke.py')
SMOKE = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(SMOKE)
CONTRACT = SMOKE.load_contract(WORK/'scripts/production-smoke-contract.json')

def canonical_html(check):
    links = ''.join(f'<link rel="alternate" hreflang="{language}" href="{url}">' for language,url in check['alternates'].items())
    return (f'<html lang="{check["language"]}"><head><title>{html.escape(check["title"])}</title>'
        f'<meta name="robots" content="index,follow"><link rel="canonical" href="{check["canonical"]}">'
        f'{links}</head><body><nav>Menu</nav><h1>{html.escape(check["h1"])}</h1></body></html>').encode()

def sitemap_xml():
    rows = []
    for check in CONTRACT['checks']:
        if check['kind']=='canonical':
            links = ''.join(f'<xhtml:link rel="alternate" hreflang="{language}" href="{url}"/>' for language,url in check['alternates'].items())
            rows.append(f'<url><loc>{check["canonical"]}</loc>{links}</url>')
    return ('<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9" xmlns:xhtml="http://www.w3.org/1999/xhtml">'+''.join(rows)+'</urlset>').encode()

def response_body(check):
    kind = check['kind']
    if kind=='canonical':
        return canonical_html(check), 'text/html'
    if kind=='not-found':
        return b'<html><head><meta name="robots" content="noindex,follow"></head><body>Missing</body></html>', 'text/html'
    if kind=='asset':
        return (WORK/'public'/check['path'].lstrip('/').split('?')[0]).read_bytes(), check['content_type']
    if kind=='robots':
        return b'User-agent: *\nAllow: /\n\nSitemap: https://shivacomputers.nl/sitemap.xml\n', 'text/plain'
    if kind=='sitemap':
        return sitemap_xml(), 'application/xml'
    return b'', 'text/plain'

def response(check):
    result = dict(id=check['id'],status=check['statuses'][0],headers={})
    if check['kind']=='private':
        return result
    body,content_type = response_body(check)
    result.update(body_b64=base64.b64encode(body).decode(),headers=dict(CONTRACT['required_headers']))
    result['headers']['content-type']=content_type
    if 'location' in check:
        result['headers']['location']=check['location']
    if check.get('no_store'):
        result['headers']['cache-control']='private,no-store'
    return result

def capture():
    return dict(mode='synthetic',source_commit=SMOKE.SOURCE_COMMIT,source_tree=SMOKE.SOURCE_TREE,responses=[response(check) for check in CONTRACT['checks'] if check['kind']!='deferred-post'])

class SmokeTests(unittest.TestCase):
    def setUp(self):
        self.capture = capture()
        self.by_id = {item['id']:item for item in self.capture['responses']}

    def assert_failed(self):
        self.assertEqual(SMOKE.evaluate(CONTRACT,self.capture)['status'],'FAIL')

    def test_all_synthetic_checks_pass_but_release_stays_pending(self):
        result = SMOKE.evaluate(CONTRACT,self.capture)
        self.assertTrue(result['offline_checks_passed'])
        self.assertEqual(result['status'],'PENDING')
        self.assertFalse(result['production_verified'])
        self.assertEqual(sum(row['result']=='PASS' for row in result['results']),53)
        self.assertEqual(sum(row['result']=='DEFERRED' for row in result['results']),1)

    def test_wrong_commit_tree_or_live_mode_rejected(self):
        for key in ('source_commit','source_tree','mode'):
            changed = copy.deepcopy(self.capture)
            changed[key]='wrong'
            with self.assertRaises(ValueError):
                SMOKE.evaluate(CONTRACT,changed)

    def test_missing_duplicate_unknown_or_post_capture_rejected(self):
        for replacement in (None,'F07-C01-EN','UNKNOWN','F07-X08'):
            changed = copy.deepcopy(self.capture)
            if replacement is None:
                changed['responses'].pop()
            else:
                changed['responses'][-1]['id']=replacement
            with self.assertRaises(ValueError):
                SMOKE.evaluate(CONTRACT,changed)

    def test_wrong_status_and_boolean_status_fail(self):
        for status in (500,True):
            self.by_id['F07-C01-EN']['status']=status
            self.assert_failed()

    def test_canonical_metadata_mutations_fail(self):
        target = self.by_id['F07-C01-EN']
        original = base64.b64decode(target['body_b64'])
        for before,after in ((b'lang="en"',b'lang="nl"'),(b'<h1>',b'<h1>Wrong '),(b'<title>',b'<title>Wrong '),(b'index,follow',b'noindex,follow'),(b'rel="canonical"',b'rel="other"'),(b'hreflang="en"',b'hreflang="fr"'),(b'<nav>',b'<div>')):
            target['body_b64']=base64.b64encode(original.replace(before,after)).decode()
            self.assert_failed()

    def test_generic_200_page_fails(self):
        self.by_id['F07-C01-EN']['body_b64']=base64.b64encode(b'<html>Maintenance</html>').decode()
        self.assert_failed()

    def test_each_required_security_header_is_enforced(self):
        target = self.by_id['F07-C01-EN']
        for header in CONTRACT['required_headers']:
            original = target['headers'].pop(header)
            self.assert_failed()
            target['headers'][header]=original

    def test_duplicate_csp_is_rejected(self):
        self.by_id['F07-C01-EN']['headers']['content-security-policy'] += "; default-src *"
        self.assert_failed()

    def test_external_redirect_and_missing_no_store_fail(self):
        target = self.by_id['F07-X02']
        target['headers']['location']='https://outside.invalid/path'
        self.assert_failed()
        target['headers']['location']='/en/remote-support'
        del target['headers']['cache-control']
        self.assert_failed()

    def test_asset_tampering_fails(self):
        for identity in ('F07-X11','F07-X12','F07-X13'):
            self.by_id[identity]['body_b64']=base64.b64encode(b'changed asset').decode()
            self.assert_failed()

    def test_xml_entities_and_wrong_url_inventory_fail(self):
        target = self.by_id['F07-X10']
        for raw in (b'<!DOCTYPE x [<!ENTITY e SYSTEM "file:///private">]><x>&e;</x>',sitemap_xml().replace(b'/nl/about',b'/nl/other'),b'<urlset>'):
            target['body_b64']=base64.b64encode(raw).decode()
            self.assert_failed()

    def test_private_body_and_exposure_fail(self):
        target = self.by_id['F07-X15']
        target['body_b64']=base64.b64encode(b'SYNTHETIC_SECRET_MARKER').decode()
        report = SMOKE.evaluate(CONTRACT,self.capture)
        self.assertEqual(report['status'],'FAIL')
        self.assertNotIn('SYNTHETIC_SECRET_MARKER',json.dumps(report))
        del target['body_b64']
        target['status']=200
        self.assert_failed()

    def test_oversized_or_invalid_body_fails(self):
        for encoded in ('!'*16,'A'*1400000):
            self.by_id['F07-C01-EN']['body_b64']=encoded
            self.assert_failed()

    def test_wrong_robots_and_indexable_error_fail(self):
        self.by_id['F07-X09']['body_b64']=base64.b64encode(b'User-agent: *\nDisallow: /').decode()
        self.assert_failed()
        self.capture=capture()
        self.capture['responses'][37]['body_b64']=base64.b64encode(b'<html><meta name="robots" content="index,follow"></html>').decode()
        self.assert_failed()

    def test_modified_contract_digest_is_rejected(self):
        with tempfile.TemporaryDirectory(dir=ROOT/'verification') as directory:
            path = Path(directory)/'contract.json'
            path.write_text(json.dumps(CONTRACT)+' ')
            with self.assertRaises(ValueError):
                SMOKE.load_contract(path)

    def test_cli_pending_exit_is_nonzero_and_report_has_no_bodies(self):
        with tempfile.TemporaryDirectory(dir=ROOT/'verification') as directory:
            source,report = Path(directory)/'capture.json',Path(directory)/'report.json'
            source.write_text(json.dumps(self.capture))
            result = subprocess.run(['python','-B',str(WORK/'scripts/verify-production-smoke.py'),'--responses',str(source),'--report',str(report)],capture_output=True)
            self.assertEqual(result.returncode,2)
            self.assertEqual(json.loads(report.read_text())['status'],'PENDING')
            self.assertNotIn('body_b64',report.read_text())

if __name__=='__main__':
    unittest.main(verbosity=2)
