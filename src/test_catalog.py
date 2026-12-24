from pathlib import Path
import sys
from catalog import read
root=Path(sys.argv[1] if len(sys.argv)>1 else r'D:\Genymotion')
paths=[root/'translations'/(m+'_en.qm') for m in ('launchpad','player')]
assert [len(read(p)) for p in paths]==[840,702]
for p in paths:
    rows=read(p)
    assert len(set((r.context,r.key,r.comment) for r in rows))==len(rows)
    assert len(set(r.key for r in rows))<len(rows)
    print(p.name,len(rows))

from catalog import compile_qm, validate
from tempfile import TemporaryDirectory
from PyQt5.QtCore import QCoreApplication,QTranslator,qVersion
app=QCoreApplication([])
def check_error(english,wrong):
    try:
        validate(english,wrong)
    except ValueError:
        return
    raise AssertionError('accepted invalid translation '+wrong)
check_error('%0:%n','%1:%n')
check_error('a\nb','甲乙')
check_error('<a href="%1">go</a>','<b>%1</b>')
check_error('&Settings','设置')
check_error('abc','')
with TemporaryDirectory() as tmp:
    for p in paths:
        rows=read(p)
        dest=Path(tmp)/p.name.replace('_en','_zh_cn')
        texts=['中文'+str(i) for i,r in enumerate(rows)]
        dest.write_bytes(compile_qm(rows,texts))
        translator=QTranslator()
        assert translator.load(str(dest.with_suffix('')))
        for r, expected in zip(rows,texts):
            for n in (-1,0,1,2):
                assert translator.translate(r.context,r.key,None,n)==expected,(r,n)
        assert translator.translate('missing','key')==''
print('Qt',qVersion(),'catalog smoke tests passed')
