"""Check the finished packages with Qt 5.15, independently of the binary writer."""
import sys,json
from pathlib import Path
from PyQt5.QtCore import QCoreApplication,QTranslator,qVersion
from catalog import FINGERPRINTS,original,read

app=QCoreApplication([])
root=Path(sys.argv[1] if len(sys.argv)>1 else r'D:\Genymotion')
table=json.loads(Path('zh.json').read_text(encoding='utf-8-sig'))
print('Qt',qVersion())
for module in FINGERPRINTS:
    base=original(root,module)
    dest=Path('build')/(module+'_zh_cn.qm')
    qm=QTranslator()
    assert qm.load(str(dest.resolve().with_suffix(''))),dest
    assert not qm.isEmpty() and len(read(dest))==len(base)
    assert app.installTranslator(qm)
    plural=0
    for r in base:
        text=table[module][r.context][r.key]
        for n in [-1,0,1,2]:
            got=qm.translate(r.context,r.key,r.comment or None,n)
            assert got==text,(r,n,got,text)
            rendered=QCoreApplication.translate(r.context,r.key,r.comment or None,n)
            assert rendered==(text if n<0 else text.replace('%n',str(n))),(r,n,rendered)
        plural+=int('%n' in text)
        if r.key in ('settings.page.title','devices.page.title','battery.widget.title','network.widget.title','%1.%n.activated.workstation'):
            print(' ',r.context,r.key,QCoreApplication.translate(r.context,r.key,None,2))
    assert app.removeTranslator(qm)
    print(module,len(base),'messages,',plural,'plural keys verified')
