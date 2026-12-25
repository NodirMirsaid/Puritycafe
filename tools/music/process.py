#!/usr/bin/env python3
"""Записи музыки: исходники с Викисклада → docs/play/audio/music/<традиция>/<slug>.mp3 и tracks.json.

    python3 tools/music/process.py --src <каталог исходников> [--only id,id] [--dry]

Список и атрибуция — tools/music/sources.json (правится руками; откуда и почему — docs/dev/music-open.md).
Исходники в git не кладутся: это оригиналы с Викисклада (имя файла = имя на Викискладе с подчёркиваниями;
если оригинал не отдавался — перекодировка Викисклада «<имя>.mp3», она отмечена в «changes»).

Обработка каждой записи (ffmpeg):
  1) вырезка [start, end] (если задана), моно для одного голоса или одного инструмента («mono»: true);
  2) срез тишины в начале и в конце (порог −50 dBFS);
  3) громкость по EBU R128: два прохода loudnorm к −18 LUFS, пик не выше −2 dBTP, сверху — лимитер на −2,5 dBFS
     (чтобы после сжатия пик остался ниже −1 dBFS). Моно меряется как двойное моно (dual_mono): браузер играет его
     одинаково в оба канала, и без этого моно-запись звучала бы на 3 LU громче стерео при тех же «−18 LUFS»;
  4) короткие нарастание и затухание (по умолчанию 0,3 с и 2,5 с; длиннее, если пьеса обрезана посередине);
  5) MP3 (LAME; .m4a сервис артефактов не принимает): 112 кбит/с стерео или 64 кбит/с моно, 44,1 кГц.
"""
from concurrent.futures import ThreadPoolExecutor
import argparse, json, os, re, subprocess, sys, tempfile

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
SPEC = os.path.join(ROOT, 'tools', 'music', 'sources.json')
OUT = os.path.join(ROOT, 'docs', 'play', 'audio', 'music')
TARGET_I, TARGET_TP, TARGET_LRA = -18.0, -2.0, 18.0
MAX_BYTES = 4 * 1024 * 1024
FIELDS = ['id', 'trad', 'moods', 'title', 'titleRu', 'performer', 'origin', 'date', 'recorded', 'licence', 'licenceUrl', 'source', 'uploader', 'changes']


def run(cmd):
    r = subprocess.run(cmd, capture_output=True, text=True)
    if r.returncode != 0:
        sys.exit('ffmpeg failed: ' + ' '.join(cmd) + '\n' + r.stderr[-2000:])
    return r


def duration(path):
    r = run(['ffprobe', '-v', 'error', '-show_entries', 'format=duration', '-of', 'default=nw=1:nk=1', path])
    return float(r.stdout.strip())


def mmss(x):
    x = int(round(float(x)))
    return f'{x // 60}:{x % 60:02d}'


def process(t, src_dir, tmp):
    src = os.path.join(src_dir, t['file_src'])
    via_mp3 = False
    if not os.path.exists(src) and os.path.exists(src + '.mp3'):
        src, via_mp3 = src + '.mp3', True  # оригинал не отдавался (HTTP 429) — перекодировка самого Викисклада
    if not os.path.exists(src):
        sys.exit('нет исходника ' + src)
    ch = '1' if t.get('mono') else '2'
    pre = []
    if t.get('start') is not None:
        pre += ['-ss', str(t['start'])]
    if t.get('end') is not None:
        pre += ['-to', str(t['end'])]
    wav = os.path.join(tmp, t['id'] + '.wav')
    sil = 'silenceremove=start_periods=1:start_threshold=-50dB:start_silence=0.15'
    # срез тишины с конца — тем же фильтром по развёрнутому звуку
    chain = ','.join([sil, 'areverse', sil, 'areverse'] + ([t['filter']] if t.get('filter') else []))
    run(['ffmpeg', '-v', 'error', '-y'] + pre + ['-i', src, '-vn', '-ac', ch, '-ar', '44100', '-af', chain, '-c:a', 'pcm_f32le', wav])
    dur = duration(wav)
    # моно в браузере звучит в обоих каналах (L = R = M): меряем и выравниваем его как двойное моно
    dm = ':dual_mono=true' if ch == '1' else ''
    m = run(['ffmpeg', '-hide_banner', '-nostats', '-i', wav, '-af', f'loudnorm=I={TARGET_I}:TP={TARGET_TP}:LRA={TARGET_LRA}{dm}:print_format=json', '-f', 'null', '-'])
    js = json.loads(re.findall(r'\{[^{}]*"input_i"[^{}]*\}', m.stderr, re.S)[-1])
    fi = t.get('fadeIn', 1.5 if t.get('start') else 0.3)
    fo = t.get('fadeOut', 4.0 if t.get('end') else 2.5)
    ln = (f'loudnorm=I={TARGET_I}:TP={TARGET_TP}:LRA={TARGET_LRA}:measured_I={js["input_i"]}:measured_TP={js["input_tp"]}'
          f':measured_LRA={js["input_lra"]}:measured_thresh={js["input_thresh"]}:offset={js["target_offset"]}:linear=true{dm}')
    af = f'{ln},aresample=44100,alimiter=limit={t.get("limit", 0.75)}:level=false:attack=3:release=80,afade=t=in:d={fi},afade=t=out:st={max(0, dur - fo):.3f}:d={fo}'
    rate = t.get('kbps', 64 if t.get('mono') else 112)
    out = os.path.join(OUT, t['file'])
    os.makedirs(os.path.dirname(out), exist_ok=True)
    run(['ffmpeg', '-v', 'error', '-y', '-i', wav, '-af', af, '-ac', ch, '-ar', '44100', '-c:a', 'libmp3lame', '-b:a', f'{rate}k', '-id3v2_version', '3', '-map_metadata', '-1',
         '-metadata', 'title=' + t['title'], '-metadata', 'artist=' + t['performer'], '-metadata', 'comment=' + t['licence'] + ' — ' + t['source'], out])
    size = os.path.getsize(out)
    if size >= MAX_BYTES:
        sys.exit(f'{t["id"]}: {size} байт ≥ 4 МБ — укоротите или снизьте битрейт')
    # итоговая громкость — для записки и проверки
    m2 = run(['ffmpeg', '-hide_banner', '-nostats', '-i', out, '-af', 'ebur128=peak=true' + (':dualmono=true' if ch == '1' else ''), '-f', 'null', '-'])
    I = float(re.findall(r'I:\s+(-?[\d.]+) LUFS', m2.stderr)[-1])
    tp = re.findall(r'Peak:\s+(-?[\d.]+|-inf) dBFS', m2.stderr)
    notes = []
    if re.search(r'\.(webm|mov)$', t['file_src']):
        notes.append('звук взят из видео (перекодировка Викисклада)')
    elif via_mp3:
        notes.append('взята перекодировка Викисклада в MP3')
    if t.get('start') or t.get('end'):
        a_, b_ = t.get('start') or 0, t.get('end')
        notes.append('взят отрывок ' + mmss(a_) + '–' + (mmss(b_) if b_ else 'конец') + f' с затуханием {fo:g} с')
    if t.get('mono'):
        notes.append('сведено в моно')
    if t.get('note'):
        notes.append(t['note'])
    notes.append(f'срезана тишина по краям, громкость выровнена (EBU R128, −18 LUFS), MP3 {rate} кбит/с')
    t['changes'] = '; '.join(notes)
    return {'dur': round(duration(out), 2), 'bytes': size, 'lufs': I, 'truePeak': float(tp[-1]) if tp and tp[-1] != '-inf' else None, 'kbps': rate, 'channels': int(ch), 'inputLufs': float(js['input_i'])}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--src', required=True)
    ap.add_argument('--only', default='')
    ap.add_argument('--dry', action='store_true')
    a = ap.parse_args()
    spec = json.load(open(SPEC, encoding='utf-8'))
    only = set(x for x in a.only.split(',') if x)
    man_path = os.path.join(OUT, 'tracks.json')
    old = {}
    if os.path.exists(man_path):
        old = {t['id']: t for t in json.load(open(man_path, encoding='utf-8')).get('tracks', [])}
    tracks = []
    with tempfile.TemporaryDirectory() as tmp:
        for t in spec['tracks']:
            t['file'] = t['trad'] + '/' + t['id'] + '.mp3'
        todo = [t for t in spec['tracks'] if not (a.dry or (only and t['id'] not in only))]
        with ThreadPoolExecutor(max_workers=os.cpu_count() or 2) as ex:  # ffmpeg — отдельные процессы, считаются разом
            done = dict(zip([t['id'] for t in todo], ex.map(lambda t: process(t, a.src, tmp), todo)))
        for t in spec['tracks']:
            t['file'] = t['trad'] + '/' + t['id'] + '.mp3'
            if (only and t['id'] not in only) or a.dry:
                meas = {k: old.get(t['id'], {}).get(k) for k in ('dur', 'bytes', 'lufs', 'truePeak', 'kbps', 'channels', 'inputLufs')}
                if 'changes' in old.get(t['id'], {}):
                    t['changes'] = old[t['id']]['changes']
            else:
                meas = done[t['id']]
                print(f'{t["id"]:32s} {meas["dur"]:7.1f} s {meas["bytes"] / 1048576:5.2f} MB  {meas["lufs"]:6.1f} LUFS (было {meas["inputLufs"]:.1f})  пик {meas["truePeak"]}')
            row = {k: t[k] for k in FIELDS if k in t}
            row['file'] = t['file']
            row.update(meas)
            for k in ('gap',):
                if k in t:
                    row[k] = t[k]
            tracks.append(row)
    man = {
        'v': 1,
        'note': 'Записи с Викисклада под открытыми лицензиями; список правится в tools/music/sources.json, файлы собирает tools/music/process.py. Подробности — docs/dev/music-open.md.',
        'loudness': {'targetLufs': TARGET_I, 'truePeak': TARGET_TP, 'mono': 'dual-mono'},
        'crossfade': 2.5,
        'tracks': tracks,
    }
    with open(man_path, 'w', encoding='utf-8') as f:
        json.dump(man, f, ensure_ascii=False, indent=1)
        f.write('\n')
    total = sum(t['bytes'] or 0 for t in tracks)
    print(f'{len(tracks)} записей, {total / 1048576:.1f} МБ → {man_path}')


if __name__ == '__main__':
    main()
