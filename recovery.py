"""Local SQLite recovery points. Only automatically managed snapshots expire."""
import datetime as dt
import json
import os
import re
import sqlite3
import uuid
from contextlib import closing
from pathlib import Path

ZONE = dt.timezone(dt.timedelta(hours=8))
TABLES = {"reports":"k,rev,sha,meta,raw,arrived", "actions":"k,i,todo,done,focus",
          "flags":"k,i,seen,star", "deadlines":"k,i,due"}
NAME = re.compile(r"FH-(daily|manual|before)-(\d{4}-\d\d-\d\d)-\d{6}-[a-f0-9]{8}\.sqlite3")

def now():
    return dt.datetime.now(ZONE)

def keep_days(days):
    ordered = sorted(set(days), reverse=True)
    keep = set(ordered[:7])
    for key, count in [(lambda d: d.isocalendar()[:2],4), (lambda d:(d.year,d.month),12)]:
        groups = set()
        for day in ordered:
            if len(groups) >= count:
                break
            if key(day) not in groups:
                groups.add(key(day))
                keep.add(day)
    return keep

def folder(h):
    return h.root / 'Backups' / 'Recovery'

def points(h):
    return [p for p in folder(h).glob('FH-*.sqlite3') if NAME.fullmatch(p.name)
            and p.is_file() and not p.is_symlink()]

def inspect(db,demo):
    if db.execute('PRAGMA integrity_check').fetchall()!=[('ok',)]:
        raise ValueError('备份完整性检查失败')
    marker,mode,prefs=db.execute('SELECT marker,demo,prefs FROM fh_snapshot').fetchone()
    if marker!='FreedomHub-1' or mode!=int(demo) or not isinstance(json.loads(prefs),dict):
        raise ValueError('备份模式或设置不匹配')
    for name,cols in TABLES.items():
        db.execute(f'SELECT {cols} FROM {name} LIMIT 0')
    return prefs

def readonly(p):
    return sqlite3.connect(p.resolve().as_uri()+'?mode=ro',uri=True)

def save(h,settings,kind='manual'):
    stamp=now()
    path=folder(h)
    path.mkdir(parents=True,exist_ok=True)
    if kind=='daily':
        for existing in points(h):
            if existing.name.startswith('FH-daily-'+stamp.date().isoformat()+'-'):
                try:
                    with closing(readonly(existing)) as db:
                        inspect(db,h.demo)
                    return existing
                except (sqlite3.Error,ValueError,TypeError):
                    continue
    dest=path/('FH-'+kind+'-'+stamp.strftime('%Y-%m-%d-%H%M%S')+'-'+uuid.uuid4().hex[:8]+'.sqlite3')
    tmp=dest.with_suffix('.part')
    try:
        with closing(sqlite3.connect(tmp)) as db:
            h.db.backup(db)
            with db:
                db.execute('CREATE TABLE fh_snapshot(marker,demo,prefs)')
                db.execute('INSERT INTO fh_snapshot VALUES(?,?,?)',('FreedomHub-1',int(h.demo),json.dumps(settings,ensure_ascii=False)))
            inspect(db,h.demo)
        os.replace(tmp,dest)
    finally:
        tmp.unlink(missing_ok=True)
    if kind=='daily':
        daily={}
        for p in points(h):
            if p.name.startswith('FH-daily-'):
                try:daily[p]=dt.date.fromisoformat(NAME.fullmatch(p.name)[2])
                except ValueError:continue
        keep=keep_days(daily.values())
        for p,day in daily.items():
            if day in keep or day>=stamp.date():continue
            try:
                with closing(readonly(p)) as db:
                    if db.execute('SELECT marker,demo FROM fh_snapshot').fetchone()!=('FreedomHub-1',int(h.demo)):continue
                p.unlink()
            except (OSError,sqlite3.Error):pass
    return dest

def restore(h,name,settings):
    if not NAME.fullmatch(name) or folder(h)/name not in points(h):
        raise ValueError('请选择本程序生成的备份')
    with closing(readonly(folder(h)/name)) as src:
        src.execute('BEGIN')
        prefs=inspect(src,h.demo)
        guard=save(h,settings,'before')
        with h.db:
            h.db.execute('BEGIN IMMEDIATE')
            for table,cols in TABLES.items():
                h.db.execute(f'DELETE FROM {table}')
                h.db.executemany(f'INSERT INTO {table}({cols}) VALUES({",".join("?" for _ in cols.split(","))})',
                                 src.execute(f'SELECT {cols} FROM {table}'))
    return prefs,guard.name
