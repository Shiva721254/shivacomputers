"""Rebind the retained route inventory to immutable R04 bytes, without network access."""
import csv
import hashlib
import html
import json
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
WORK = ROOT/'deployment-work'
SOURCE = Path(r'C:\Users\shiva\Desktop\shiva-computers\sc-web-release-001')
PLAN = SOURCE/'handoff-r02/Owner-Reference/Deployment-Planning'
COMMIT = '55dbdcb1a9cebf05ae709a38547fb32fce178f62'
TREE = '803de4832f810ed3de952721bb9212b7e344598e'

def translations(language):
    code = 'echo json_encode(require $argv[1], JSON_UNESCAPED_UNICODE);'
    raw = subprocess.check_output(['php','-r',code,str(WORK/'translations'/f'{language}.php')])
    return json.loads(raw)

def canonical_checks():
    retained = json.loads((SOURCE/'analysis/route-smoke-matrix.json').read_text())
    headings = {row['path']:row['h1'] for row in retained['canonicalPages']}
    languages = {language:translations(language) for language in ('en','nl')}
    rows = list(csv.DictReader((PLAN/'CANONICAL-32.csv').open(encoding='utf-8')))
    return [canonical_check(row,languages,headings) for row in rows]

def canonical_check(row,languages,headings):
    language = row['html_lang']
    page = row['path'][4:] or 'home'
    title = languages[language]['meta.'+page+'.title']
    heading = html.unescape(headings[row['path']])
    assert heading in languages[language].values()
    return dict(id=row['id'],method='GET',path=row['path'],statuses=[200],kind='canonical',language=language,title=title,h1=heading,canonical=row['canonical'],alternates={key:row['hreflang_'+key.replace('-','_')] for key in ('en','nl','x-default')},robots='index, follow')

def special_checks():
    rows = list(csv.DictReader((PLAN/'SPECIAL-PROBES.csv').open(encoding='utf-8')))
    checks = []
    for row in rows:
        number = int(row['id'][5:])
        check = dict(id=row['id'],method=row['method'],path=row['path'],statuses=[int(value) for value in row['expected'].split(' or ')])
        configure_special(check,number)
        checks.append(check)
    return checks

def configure_special(check,number):
    kinds = {6:'not-found',7:'not-found',8:'deferred-post',9:'robots',10:'sitemap',11:'asset',12:'asset',13:'asset',22:'https-redirect'}
    check['kind'] = 'private' if 14<=number<=21 else kinds.get(number,'redirect')
    redirects = {1:'/en',2:'/en/remote-support',3:'/nl/remote-support',4:'/en',5:'/nl/services',22:'https://shivacomputers.nl/en'}
    if number in redirects:
        check['location'] = redirects[number]
    if number in (2,3):
        check['no_store'] = True
    if number in (11,12,13):
        path = WORK/'public'/check['path'].lstrip('/').split('?')[0]
        check.update(sha256=hashlib.sha256(path.read_bytes()).hexdigest(),content_type='image/svg+xml' if number==13 else 'text/css')
    if number==8:
        check['deferred_reason'] = 'Separate production POST authorization required; no request permitted.'

def main():
    headers = {'x-content-type-options':'nosniff','x-frame-options':'DENY','referrer-policy':'strict-origin-when-cross-origin','content-security-policy':"default-src 'none'; style-src 'self'; img-src 'self'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'"}
    contract = dict(schema_version=1,source_commit=COMMIT,source_tree=TREE,origin='https://shivacomputers.nl',mode='offline-synthetic-only',network_execution_enabled=False,max_body_bytes=1048576,required_headers=headers,checks=canonical_checks()+special_checks())
    assert len(contract['checks'])==54
    (WORK/'scripts').mkdir(exist_ok=True)
    (WORK/'scripts/production-smoke-contract.json').write_text(json.dumps(contract,indent=2,ensure_ascii=False)+'\n',encoding='utf-8')
    print('Bound 32 canonical and 22 special checks to R04; one POST remains deferred.')

if __name__ == '__main__':
    main()
