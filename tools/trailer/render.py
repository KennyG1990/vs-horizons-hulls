import json,sys,time; sys.path.insert(0,sys.argv[1]); import dir as D
d=D.Director(); slug="build-the-sky-vintage-story"
print(d.call("edit_timeline",slug=slug,ops=[{"op":"set","id":"x1","volume":1.0,"fade_out":1.5},{"op":"set","id":"x2","volume":.68},{"op":"set","id":"f-s26","fade_out":1.2}])[:120])
r=d.call("assemble_film",slug=slug); print(r[:900])
try: j=json.loads(r).get("job") or json.loads(r).get("job_id")
except Exception: j=None
while j:
    q=d.call("job_status",slug=slug,job=j) ; print(q[:200].replace("\n"," "))
    if '"running"' not in q and '"queued"' not in q: break
    time.sleep(5)
print(d.call("qc_film",slug=slug)[:1800]); d.close()
