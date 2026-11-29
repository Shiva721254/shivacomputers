#!/usr/bin/env python3
"""Offline synthetic smoke validation. No network transport or deployment operations."""
import argparse
import base64
import hashlib
import json
import re
import sys
import xml.etree.ElementTree as ET
from datetime import datetime, timezone
from html.parser import HTMLParser
from pathlib import Path
from urllib.parse import urljoin, urlsplit

MAX_CAPTURE_BYTES = 64 * 1024 * 1024
SOURCE_COMMIT = '55dbdcb1a9cebf05ae709a38547fb32fce178f62'
SOURCE_TREE = '803de4832f810ed3de952721bb9212b7e344598e'
CONTRACT_SHA256 = '48e4b96f1b553e6ce8d67e23f1421c09f3c5962a03375a6a9274f5803a5e8bf7'
ORIGIN = 'https://shivacomputers.nl'
XML_URL = '{http://www.sitemaps.org/schemas/sitemap/0.9}'
XML_HTML = '{http://www.w3.org/1999/xhtml}'


def require(condition, reason):
    if not condition:
        raise ValueError(reason)


def read_json(path, limit):
    with path.open('rb') as stream:
        raw = stream.read(limit + 1)
    require(len(raw) <= limit, 'input_size_exceeded')
    return json.loads(raw)


def load_contract(path):
    require(path.stat().st_size <= 262144, 'contract_size')
    require(hashlib.sha256(path.read_bytes()).hexdigest() == CONTRACT_SHA256, 'contract_digest')
    contract = read_json(path, 262144)
    require(contract['schema_version'] == 1, 'contract_schema')
    require(contract['source_commit'] == SOURCE_COMMIT, 'source_commit')
    require(contract['source_tree'] == SOURCE_TREE, 'source_tree')
    require(contract['origin'] == ORIGIN, 'origin')
    require(contract['mode'] == 'offline-synthetic-only', 'execution_mode')
    require(contract['network_execution_enabled'] is False, 'network_prohibited')
    require(contract['max_body_bytes'] == 1048576, 'body_limit')
    validate_inventory(contract['checks'])
    return contract


def validate_inventory(checks):
    canonical = [f'F07-C{number:02d}-{lang}' for number in range(1, 17) for lang in ('EN', 'NL')]
    expected = set(canonical + [f'F07-X{number:02d}' for number in range(1, 23)])
    require(len(checks) == 54 and {check['id'] for check in checks} == expected, 'probe_inventory')
    require(sum(check['kind'] == 'canonical' for check in checks) == 32, 'canonical_count')
    for check in checks:
        validate_probe(check)


def validate_probe(check):
    require(check['method'] == ('POST' if check['id'] == 'F07-X08' else 'GET'), 'method_prohibited')
    require(check['kind'] != 'deferred-post' or check['id'] == 'F07-X08', 'unexpected_deferral')
    require(check['id'] != 'F07-X08' or check['kind'] == 'deferred-post', 'post_must_be_deferred')
    path = check['path']
    require(path.startswith('/') and not path.startswith('//') or path == 'http://shivacomputers.nl/en', 'target_origin')
    require(not any(character in path for character in ('\r', '\n', '\\', '#')), 'unsafe_path')
    require(check['statuses'] and all(type(status) is int for status in check['statuses']), 'statuses')


class PageMarkup(HTMLParser):
    def __init__(self):
        super().__init__(convert_charrefs=True)
        self.elements = []
        self.active = []
        self.text = {'title': [], 'h1': []}

    def handle_starttag(self, tag, attributes):
        require(len(attributes) == len(dict(attributes)), 'duplicate_html_attribute')
        self.elements.append((tag, dict(attributes)))
        if tag in self.text:
            self.active.append(tag)

    def handle_endtag(self, tag):
        if tag in self.active:
            self.active.remove(tag)

    def handle_data(self, data):
        for tag in self.active:
            self.text[tag].append(data)

    def attributes(self, tag):
        return [attributes for element, attributes in self.elements if element == tag]

    def value(self, tag):
        require(len(self.attributes(tag)) == 1, 'html_element_count')
        return ' '.join(''.join(self.text[tag]).split())


def decode_body(response, limit):
    encoded = response.get('body_b64', '')
    require(type(encoded) is str and len(encoded) <= (limit + 2) // 3 * 4, 'body_size_exceeded')
    raw = base64.b64decode(encoded, validate=True)
    require(len(raw) <= limit, 'body_size_exceeded')
    return raw


def normalize_headers(response):
    values = response['headers']
    require(type(values) is dict, 'headers_shape')
    headers = {name.lower(): value for name, value in values.items()}
    require(len(headers) == len(values), 'duplicate_header')
    require(all(type(value) is str for value in headers.values()), 'header_value')
    return headers


def security_headers(headers, contract):
    for name, expected in contract['required_headers'].items():
        actual = headers.get(name, '')
        if name == 'content-security-policy':
            require(csp_directives(actual) == csp_directives(expected), 'security_csp')
        else:
            require(actual.lower() == expected.lower(), 'security_header')


def csp_directives(value):
    parts = [directive.split() for directive in value.split(';') if directive.strip()]
    require(len(parts) == len({part[0] for part in parts}), 'duplicate_csp_directive')
    return {part[0]: sorted(part[1:]) for part in parts}


def parse_html(raw, headers):
    require(headers.get('content-type', '').split(';')[0].strip() == 'text/html', 'html_content_type')
    text = raw.decode('utf-8')
    require(not re.search(r'(?:Fatal error|Warning|Parse error):', text), 'php_error_output')
    page = PageMarkup()
    page.feed(text)
    page.close()
    require(not any('preview-notice' in entry.get('class', '').split() for _, entry in page.elements), 'preview_notice')
    return page


def meta_values(page, name):
    return [entry.get('content', '') for entry in page.attributes('meta') if entry.get('name') == name]


def canonical_page(check, response, contract):
    headers = normalize_headers(response)
    security_headers(headers, contract)
    page = parse_html(decode_body(response, contract['max_body_bytes']), headers)
    require([entry.get('lang') for entry in page.attributes('html')] == [check['language']], 'html_language')
    require(page.value('title') == check['title'], 'page_title')
    require(page.value('h1') == check['h1'], 'page_heading')
    require([value.replace(' ', '') for value in meta_values(page, 'robots')] == ['index,follow'], 'robots_meta')
    links = page.attributes('link')
    require([link.get('href') for link in links if link.get('rel') == 'canonical'] == [check['canonical']], 'canonical_url')
    alternatives = [link for link in links if link.get('rel') == 'alternate']
    require(len(alternatives) == 3, 'hreflang_count')
    require({link.get('hreflang'): link.get('href') for link in alternatives} == check['alternates'], 'hreflang')
    require(any(tag == 'nav' for tag, _ in page.elements), 'navigation_missing')


def redirect(check, response, contract):
    headers = normalize_headers(response)
    location = headers.get('location', '')
    require(bool(location) and not any(char in location for char in ('\r', '\n', '\\')), 'redirect_location')
    expected = urljoin(contract['origin'], check['location'])
    target = urljoin(contract['origin'] + check['path'], location)
    require(target == expected and urlsplit(target).netloc == urlsplit(ORIGIN).netloc, 'redirect_target')
    if check.get('no_store'):
        require('no-store' in [part.strip() for part in headers.get('cache-control', '').lower().split(',')], 'redirect_cache')


def not_found(check, response, contract):
    headers = normalize_headers(response)
    security_headers(headers, contract)
    page = parse_html(decode_body(response, contract['max_body_bytes']), headers)
    require(any('noindex' in value.split(',') for value in meta_values(page, 'robots')), 'error_noindex')
    require(not any(entry.get('rel') == 'canonical' for entry in page.attributes('link')), 'error_canonical')


def asset(check, response, contract):
    headers = normalize_headers(response)
    require(headers.get('content-type', '').split(';')[0] == check['content_type'], 'asset_content_type')
    raw = decode_body(response, contract['max_body_bytes'])
    require(hashlib.sha256(raw).hexdigest() == check['sha256'], 'asset_digest')


def robots(check, response, contract):
    headers = normalize_headers(response)
    require(headers.get('content-type', '').split(';')[0] == 'text/plain', 'robots_content_type')
    lines = decode_body(response, contract['max_body_bytes']).decode('utf-8').splitlines()
    expected = ['User-agent: *', 'Allow: /', 'Sitemap: ' + ORIGIN + '/sitemap.xml']
    require([line.strip() for line in lines if line.strip()] == expected, 'robots_policy')


def sitemap(check, response, contract):
    headers = normalize_headers(response)
    require(headers.get('content-type', '').split(';')[0] in ('application/xml', 'text/xml'), 'sitemap_content_type')
    raw = decode_body(response, contract['max_body_bytes'])
    text = raw.decode('utf-8')
    require(not re.search(r'<!\s*(?:DOCTYPE|ENTITY)', text, re.I), 'xml_declaration_prohibited')
    root = ET.fromstring(text)
    require(root.tag == XML_URL + 'urlset', 'sitemap_root')
    expected = {item['canonical']: item['alternates'] for item in contract['checks'] if item['kind'] == 'canonical'}
    require(len(root) == len(expected), 'sitemap_count')
    require({child.findtext(XML_URL + 'loc') for child in root} == set(expected), 'sitemap_urls')
    for child in root:
        sitemap_alternates(child, expected)


def sitemap_alternates(child, expected):
    require(child.tag == XML_URL + 'url', 'sitemap_child')
    require(len(child.findall(XML_URL + 'loc')) == 1, 'sitemap_location_count')
    links = child.findall(XML_HTML + 'link')
    require(len(links) == 3 and all(link.get('rel') == 'alternate' for link in links), 'sitemap_alternates')
    require({link.get('hreflang'): link.get('href') for link in links} == expected[child.findtext(XML_URL + 'loc')], 'sitemap_hreflang')


def private_status(check, response, contract):
    require('body_b64' not in response, 'private_body_capture_prohibited')
    require(response['status'] in (403, 404), 'private_exposure')


def validate_capture(capture, contract):
    require(capture['mode'] == 'synthetic', 'live_capture_prohibited')
    require(capture['source_commit'] == contract['source_commit'], 'capture_commit')
    require(capture['source_tree'] == contract['source_tree'], 'capture_tree')
    expected = {check['id'] for check in contract['checks'] if check['kind'] != 'deferred-post'}
    responses = capture['responses']
    require(type(responses) is list and len(responses) == len(expected), 'response_count')
    require({response['id'] for response in responses} == expected, 'response_inventory')
    return {response['id']: response for response in responses}


def evaluate_check(check, response, contract):
    validators = {'canonical': canonical_page, 'redirect': redirect, 'https-redirect': redirect, 'not-found': not_found, 'asset': asset, 'robots': robots, 'sitemap': sitemap, 'private': private_status}
    try:
        require(type(response['status']) is int and response['status'] in check['statuses'], 'http_status')
        validators[check['kind']](check, response, contract)
        return dict(id=check['id'], result='PASS', reason='synthetic_response_matches')
    except (ValueError, KeyError, TypeError, ET.ParseError):
        return dict(id=check['id'], result='FAIL', reason='synthetic_response_mismatch')


def evaluate(contract, capture):
    responses = validate_capture(capture, contract)
    results = []
    for check in contract['checks']:
        if check['kind'] == 'deferred-post':
            results.append(dict(id=check['id'], result='DEFERRED', reason='separate_post_authorization_required'))
        else:
            results.append(evaluate_check(check, responses[check['id']], contract))
    failed = any(result['result'] == 'FAIL' for result in results)
    return dict(status='FAIL' if failed else 'PENDING', offline_checks_passed=not failed, production_verified=False, results=results)


def arguments():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--contract', type=Path, default=Path(__file__).with_name('production-smoke-contract.json'))
    parser.add_argument('--responses', type=Path, help='Synthetic captured-response JSON; no live captures')
    parser.add_argument('--report', type=Path, required=True)
    return parser.parse_args()


def execute(options):
    contract = load_contract(options.contract)
    if options.responses:
        report = evaluate(contract, read_json(options.responses, MAX_CAPTURE_BYTES))
    else:
        report = dict(status='CONTRACT_VALID', production_verified=False, checks=54, deferred_post=1)
    report.update(source_commit=SOURCE_COMMIT, source_tree=SOURCE_TREE, observed_at=datetime.now(timezone.utc).isoformat())
    report['contract_sha256'] = hashlib.sha256(options.contract.read_bytes()).hexdigest()
    options.report.write_text(json.dumps(report, indent=2) + '\n', encoding='utf-8')
    return {'CONTRACT_VALID': 0, 'FAIL': 1, 'PENDING': 2}[report['status']]


def main():
    options = arguments()
    try:
        return execute(options)
    except (ValueError, KeyError, TypeError, OSError):
        failure = dict(status='FAIL', reason='invalid_input_or_output', production_verified=False)
        try:
            options.report.write_text(json.dumps(failure) + '\n', encoding='utf-8')
        except OSError:
            print(json.dumps(failure))
        return 1


if __name__ == '__main__':
    sys.exit(main())
