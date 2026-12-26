# waits until enough memory is free, then lets the robot play: runclient.sh sail show build
free() { python -c "
import ctypes
class M(ctypes.Structure): _fields_=[('l',ctypes.c_ulong),('p',ctypes.c_ulong)]+[(n,ctypes.c_ulonglong) for n in 'abcdefg']
m=M(); m.l=ctypes.sizeof(m); ctypes.windll.kernel32.GlobalMemoryStatusEx(ctypes.byref(m)); print(int(m.b/2**20))"; }
for i in $(seq 1 90); do F=$(free); [ "$F" -gt ${NEED:-5500} ] && break; sleep 10; done; echo "free $F MB after $i tries"
[ "$F" -gt ${NEED:-5500} ] && python "$(dirname "$0")/client.py" "$@" > "$(dirname "$0")/../run/test/client-run.txt" 2>&1; echo "exit $?"
