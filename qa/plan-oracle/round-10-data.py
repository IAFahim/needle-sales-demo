from datetime import date, datetime, timedelta, timezone
from zoneinfo import ZoneInfo
import json
for name, day in [
  ('America/New_York','2026-03-08'),('America/New_York','2026-11-01'),
  ('Europe/London','2026-03-29'),('Europe/London','2026-10-25'),
  ('Australia/Lord_Howe','2026-04-05'),('Australia/Lord_Howe','2026-10-04'),
  ('America/St_Johns','2026-11-01'),('Asia/Dhaka','2026-12-13'),
  ('Asia/Kathmandu','2026-12-14'),('America/Phoenix','2026-03-08')]:
    zone = ZoneInfo(name)
    for i in range(32):
        wall = datetime.fromisoformat(day) + timedelta(minutes=i*15)
        a,b=[wall.replace(tzinfo=zone, fold=f).utcoffset() for f in (0,1)]
        for offset in sorted({a,b,a+timedelta(minutes=15),a-timedelta(minutes=15)}):
            candidate=wall.replace(tzinfo=timezone(offset))
            utc=candidate.astimezone(timezone.utc)
            actual=utc.astimezone(zone)
            valid=(actual.replace(tzinfo=None)==wall and actual.utcoffset()==offset)
            print(json.dumps({'zone':name,'stamp':candidate.isoformat(),'valid':valid,'utc':utc.isoformat(),'day':wall.date().isoformat()}))
