"""Edit DependencyModules.txt: python modules_edit.py "<add folder line>" "<prefix to drop>"..."""
import re, sys
p = 'Assets/Scripts/Tests/Editor/Core/DependencyModules.txt'
s = open(p, encoding='utf-8', newline='').read()
add, drops = sys.argv[1], sys.argv[2:]
for d in drops:
    s, n = re.subn(r'^' + re.escape(d) + r'(?![\w/])[^\n]*\n', '', s, flags=re.M)
    print(f'{n} x {d}')
if add and add not in s:
    s = s.replace('folder Platform/Assets = Platform/Assets\n', add + '\nfolder Platform/Assets = Platform/Assets\n')
open(p, 'w', encoding='utf-8', newline='').write(s)
