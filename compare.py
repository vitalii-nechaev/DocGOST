"""Run from the workspace after DocGOST2 test examples. Requires pdfplumber."""
import pathlib, pdfplumber, shutil, math
root=pathlib.Path("examples")
out=pathlib.Path("comparison")
out.mkdir(exist_ok=True)
def edges(page):
    result=set()
    for e in page.edges:
        x,y,X,Y=[round(e[k]*25.4/72,3) for k in ('x0','top','x1','bottom')]
        if not e.get("stroke", True):continue
        if abs(x-X)<0.01:
            result.add(('v',x,y,Y))
        elif abs(y-Y)<0.01:
            # Exclude short text underlines inside the name column.
            if e["object_type"]=="line" and 110<x<164 and 20<y<225 and X-x<50 and page.width<700:continue
            result.add(('h',y,x,X))
    return sorted(result)
def delta(first,second):
    worst=0;bad=set()
    for kind,pos,l,r in first:
        candidates=[(abs(pos-p),u,v) for k,p,u,v in second if k==kind and abs(pos-p)<1]
        # Check both endpoints and the intervening segment every 0.5 mm or less.
        steps=max(1,math.ceil((r-l)*2))
        for j in range(steps+1):
            t=l+(r-l)*j/steps
            d=min((max(dp,u-t,t-v) for dp,u,v in candidates),default=1000)
            worst=max(d,worst)
            if d>.5:
                bad.add((kind,pos,l,r))
                break
    return worst,bad
def content(p,kind):
    top,height,count=(32,8.25,24) if kind==3 else (20,8.86,23)
    rows=['']*count
    for char in p.chars:
        y=(char['top']+char['bottom'])*25.4/144
        if not char['upright'] or char['x0']*25.4/72<19.9:continue
        row=int((y-top)//height)
        if 0<=row<count:rows[row]+=char['text']
    return [''.join(v.split()) for v in rows]
rows=[]
ok=True
for f in sorted(root.glob('[АЯ]*.pdf')):
    kind=1 if '758724' in f.name else 2 if 'ПЭ3' in f.name else 3 if 'ВП' in f.name else 0
    prefix='second' if kind!=1 and f.name.startswith('Я') else 'new'
    path=out/f.name
    shutil.copyfile(root/f'{prefix}{kind}.pdf',path)
    with pdfplumber.open(f) as old,pdfplumber.open(path) as new:
        assert len(old.pages)==len(new.pages)==2
        for n,(a,b) in enumerate(zip(old.pages,new.pages),1):
            assert (a.width,a.height)==(b.width,b.height)
            if n==1:
                oldtext,newtext=content(a,kind),content(b,kind)
                for j,(aa,bb) in enumerate(zip(oldtext,newtext)):
                    if aa!=bb:print("TEXT",j+1,aa,bb);ok=False
            u,v=edges(a),edges(b)
            assert len(u)>50 and len(v)>45
            if n==2:
                # The requested row pitch supersedes the reference's 15-row grid.
                pitch=8.25 if kind==3 else 8.86
                lines=sorted(y for orient,y,x1,x2 in v if orient=="h" and x2-x1>184 and 41.9<=y<276.9)
                assert len(lines)==math.floor(235/pitch)+1
                assert all(abs(y-(42+j*pitch))<0.02 for j,y in enumerate(lines))
                def common(lines):
                    for orient,p0,l,r in lines:
                        if orient=="h" and 42.5<p0<276.9 and l>19:continue
                        if orient=="v" and 29<p0<204 and 42<r<278:
                            r=min(r,42+math.floor(235/pitch)*pitch)
                            if l>r:continue
                        yield orient,p0,l,r
                u,v=list(common(u)),list(common(v))
            d1,m=delta(u,v);d2,e=delta(v,u)
            if m or e:ok=False
            print(f.name[:19],n,'missing',len(m),sorted(m)[:3],'extra',len(e),sorted(e)[:3])
            rows.append(f'|{f.stem}|{n}|{len(m)}|{len(e)}|{max(d1,d2):.3f}|')
(out/'Report.md').write_text("""# Сверка с семью эталонами

Проверены число страниц, размер каждой страницы и границы таблиц, рамок, штампов. Для каждого горизонтального и вертикального отрезка проверены концы и точки с интервалом до 0,5 мм. Расстояние измерено по максимуму отклонений двух координат до ближайшей параллельной линии в обоих направлениях. Допуск 0,5 мм. Короткие подчёркивания заголовков в графе наименования спецификации исключены. Сопоставлен текст строк основной части таблиц с исключением пробельных символов. Метод не оценивает начертание текста, толщину штрихов и реквизиты.

|Эталон|Лист|Пропущено|Лишних|Макс. отклонение, мм|
|---|---:|---:|---:|---:|
"""+'\n'.join(rows)+'\n',encoding='utf8')
assert len(rows)==14 and ok
with (out/'Report.md').open('a',encoding='utf8') as report:
    report.write("""
## Различия и нормативная проверка

Строки основной части всех семи таблиц совпали после удаления пробельных символов. Для серии ЯМУИ.468361.003 использована копия исходного проекта с изменёнными по эталонам реквизитами, которая сохранена отдельно. Для платы ЯМУИ.758724.001 использованы собственные данные из проекта. В эталоне этой платы на листе регистрации указан номер основной спецификации АБВГ.468361.003. В новой версии выведен номер самой платы. Коды документов присоединяются без пробела по заданию.

- [ГОСТ Р 2.106-2019, приложение А, формы 1 и 1а](https://meganorm.ru/Data/708/70838.pdf#page=22). А4, шапка 15 мм, графы 6, 6, 8, 70, 63, 10, 22 мм. В стандартном режиме строки 8,86 мм на первом листе и 257/29 мм на последующих, выше минимума 8 мм.
- [Формы 5 и 5а](https://files.stroyinf.ru/Data/708/70838.pdf#page=26). ВП на А3, шапка 27 мм, ширины 7, 60, 45, 70, 55, 70, четыре по 16 и 24 мм. У штатных строк высота 8,25 и 245/29 мм.
- [ГОСТ 2.701-2008, раздел 5.7](https://mentor2022.khai.edu/pluginfile.php?file=%2F233943%2Fmod_resource%2Fcontent%2F1%2F%D0%93%D0%9E%D0%A1%D0%A2+2+701.pdf#page=12). ПЭ3 на А4 с четырьмя графами 20, 110, 10, 45 мм.
- [ГОСТ Р 2.104-2023, приложение Б](https://base.garant.ru/408164565/f7ee959fd36b5699076b35abf4f52c5c/). Проверены рамки, габариты основных надписей 185 × 40 и 185 × 15 мм, дополнительные графы. Проверка содержимого подписей и утверждения документа остаётся за исполнителем.
- [ГОСТ Р 2.503-2023, приложение Б](https://base.garant.ru/408203855/f7ee959fd36b5699076b35abf4f52c5c/). Лист регистрации на А4 с двухуровневой шапкой. По запросу пользователя сетка тела ЛР проверяется отдельно от эталона. Вместо 15 строк проверены 26 строк по 8,86 мм в спецификациях и ПЭ3, 28 по 8,25 мм в ВП. Сравнение с эталоном исключает изменённый участок сетки.
- [ГОСТ 2.304-81](https://www.minexp.ru/assets/files/GOST/gost-2-304-81/gost-2-304-81.pdf#page=2). Номинальные размеры заданы по высоте прописной буквы в миллиметрах. Они отличаются от размеров в пунктах в оригинале, поэтому переносы и положение текста внутри строки могут отличаться. Уменьшение кегля и пользовательские шрифты требуют проверки.
- [ГОСТ 28388-89, форма 10](https://files.stroyinf.ru/Data2/1/4294826/4294826394.pdf#page=31). У ВН предусмотрены номер строки, обозначение, наименование и примечание. В архиве отсутствует эталон ВН. Шаблон ВН по образцу ПЭ3 — пользовательский.

Вывод относится к перечисленным параметрам и тестовым данным. Геометрия произвольных пользовательских шаблонов, корректность всех реквизитов и фактические размеры при масштабировании принтером не проверялись.
""")
