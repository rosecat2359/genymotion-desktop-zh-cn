"""Read Genymotion 3.12 Qt catalogs and compile the Chinese translation table."""
from pathlib import Path
from dataclasses import dataclass
import hashlib, struct, json, sys, re
from collections import Counter
MAGIC=bytes.fromhex('3cb86418caef9c95cd211cbf60a1bddd')
@dataclass
class Message:
    context: str
    key: str
    comment: str
    forms: list
    hash: int

def field(data, pos):
    t, n = struct.unpack_from('>BI', data, pos)
    pos += 5
    if n == 0xffffffff:
        n = 0
    if pos+n > len(data):
        raise ValueError('truncated Qt resource')
    return t, data[pos:pos+n], pos+n

def read(path):
    data=Path(path).read_bytes()
    if data[:16] != MAGIC:
        raise ValueError('not a Qt catalog')
    blocks={}
    pos=16
    while pos < len(data):
        tag, value, pos = field(data,pos)
        blocks[tag]=value
    buf=blocks[0x69]
    rows=[]
    for h, pos in sorted(struct.iter_unpack('>II',blocks[0x42]), key=lambda pair:pair[1]):
        fields={}
        forms=[]
        while buf[pos]!=1:
            tag, value, pos=field(buf,pos)
            if tag==3:
                forms.append(value.decode('utf-16-be'))
            elif tag in (6,7,8):
                fields[tag]=value.decode('utf-8')
            else:
                raise ValueError('unknown message field %d'%tag)
        rows.append(Message(fields[7], fields[6], fields.get(8,''), forms, h))
    return rows

FINGERPRINTS={
    'launchpad':'383e9515961a90fc07730f19fa63e881460c1b8fcfa995f67ae44c4915df11cb',
    'player':'c019ab7607044f691966ddd38ff82926c730e9699925732851240d8f1a624855',
}
def validate(english, localized):
    if not isinstance(localized,str) or not localized.strip() or '\0' in localized:
        raise ValueError('empty or invalid text')
    for pattern in (r'%L?(?:[0-9]+|n)',r'&(?:[a-zA-Z]+|#\d+);',r'\n',r'(?<!\w)&[A-Z]'):
        if Counter(re.findall(pattern,english))!=Counter(re.findall(pattern,localized)):
            raise ValueError('changed token '+pattern)
    tags=r'</?[a-zA-Z][^<>]*>'
    if re.findall(tags,english)!=re.findall(tags,localized):
        raise ValueError('changed markup')

def frame(tag, data):
    return struct.pack('>BI',tag,len(data))+data

def compile_qm(rows, texts):
    # Qt 5 stores big-endian message offsets in an ordered hash index.
    # Only the translation changes. Context, ID, comment and lookup hash stay intact.
    buf=bytearray()
    offsets=[]
    if len(rows)!=len(texts):
        raise ValueError('catalog size mismatch')
    for r, text in zip(rows,texts):
        offsets.append((r.hash,len(buf)))
        buf.extend(frame(3,text.encode('utf-16-be')))
        for tag,value in [(8,r.comment),(6,r.key),(7,r.context)]:
            buf.extend(frame(tag,value.encode('utf-8')))
        buf.append(1)
    index=b''.join(struct.pack('>II',*pair) for pair in sorted(offsets))
    # Mandarin uses one form for all counts, so no plural rule block is needed.
    return MAGIC+frame(0xa7,b'zh_CN')+frame(0x42,index)+frame(0x69,bytes(buf))

def original(root, module):
    path=root/'translations'/(module+'_en.qm')
    if hashlib.sha256(path.read_bytes()).hexdigest()!=FINGERPRINTS[module]:
        raise ValueError('wrong Genymotion Desktop 3.12.0 resource: '+str(path))
    return read(path)

def build(root):
    table=json.loads(Path('zh.json').read_text(encoding='utf-8-sig'))
    out=Path('build')
    out.mkdir(exist_ok=True)
    for module in FINGERPRINTS:
        rows=original(root,module)
        translated=[]
        for r in rows:
            text=table[module][r.context][r.key]
            try:
                validate(r.forms[0],text)
            except ValueError as e:
                raise ValueError('%s / %s / %s: %s'%(module,r.context,r.key,e)) from e
            translated.append(text)
        if sum(len(mapping) for mapping in table[module].values()) != len(rows):
            raise ValueError('unexpected key count')
        path=out/(module+'_zh_cn.qm')
        path.write_bytes(compile_qm(rows,translated))
        print(path,len(translated),'messages')

if __name__=='__main__':
    build(Path(sys.argv[1] if len(sys.argv)>1 else r'D:\Genymotion'))
