"""Puts the whole trailer together in Director: g.py FILMDIR [voice]"""
import json,sys,os,glob; sys.path.insert(0,sys.argv[1]); import dir as D
W=os.path.join(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))), "run", "film", ""); sys.path.insert(0,W); import cut, titles
d=D.Director(); slug="build-the-sky-vintage-story"
def ok(r,what):
    if r.startswith("ERROR") or '"error"' in r[:300]: print("!!",what,r[:400])
    return r
for n,f,_,sec,_,_ in cut.SHOTS:
    p=W+"shots/"+n+".mp4"
    if os.path.exists(p): ok(d.call("hand_in",slug=slug,kind="clip",id=n[:3],file_path=p,follows_text=False),n)
    else: print("missing",n)
t=json.loads(d.call("get_timeline",slug=slug)); have=[i["id"] for i in t["timeline"]["items"] if i["track"] in("overlay","titles","effects","music","voice")]
if have: ok(d.call("edit_timeline",slug=slug,ops=[{"op":"delete","id":i} for i in have]),"delete")
ok(d.call("edit_timeline",slug=slug,ops=[{"op":"reset"}]),"reset")
t=json.loads(d.call("get_timeline",slug=slug)); film=[i for i in t["timeline"]["items"] if i["track"]=="film"]
ok(d.call("edit_timeline",slug=slug,ops=[{"op":"join","id":i["id"],"transition":"cut","seconds":0} for i in film[1:]]),"cuts")
t=json.loads(d.call("get_timeline",slug=slug)); at=0
for n,_,_,sec,_,_ in cut.SHOTS:
    it=next((i for i in t["timeline"]["items"] if i["id"]=="f-"+n[:3]),None)
    if it is None: continue
    if abs(it.get("in",0))>.01 or abs(it.get("out",0)-sec)>.05: ok(d.call("edit_timeline",slug=slug,ops=[{"op":"trim","id":it["id"],"in":0,"out":sec}]),"trim "+n)
def bin_(path):
    r=json.loads(ok(d.call("add_to_bin",slug=slug,file_path=path),path)); return r["added"]["id"] if isinstance(r.get("added"),dict) else r["added"]
old=json.loads(d.call("get_film",slug=slug)).get("bin") or []
known={}
for b in old if isinstance(old,list) else []: known[b.get("name") or os.path.basename(b.get("path",""))]=b.get("id")
print("bin holds",list(known)[:40])
ops=[]
for path,track in ((W+"music-beside.wav","music"),(W+"effects.wav","effects")): i=bin_(path); r=json.loads(ok(d.call("edit_timeline",slug=slug,ops=[{"op":"place","file":i,"track":track,"start":0}]),track)); print(track,i,r.get("made"))
for n,_,start,sec in titles.TITLES:
    i=bin_(W+"titles/"+n+".png"); r=json.loads(ok(d.call("edit_timeline",slug=slug,ops=[{"op":"place","file":i,"track":"overlay","start":start}]),n)); m=(r.get("made") or [None])[0]
    if m: ok(d.call("edit_timeline",slug=slug,ops=[{"op":"trim","id":m,"in":0,"out":sec},{"op":"set","id":m,"fade_in":.12,"fade_out":.2,"x":.5,"y":.5,"size":1.0}]),"set "+n)
r=json.loads(d.call("get_timeline",slug=slug)); print("seconds",r["seconds"]); print(json.dumps([{k:v for k,v in i.items() if k!="source"} for i in r["timeline"]["items"] if i["track"]!="film"][:4])); print([(i["id"],i.get("start",0)) for i in r["timeline"]["items"] if i["track"]=="film"])
d.close()
