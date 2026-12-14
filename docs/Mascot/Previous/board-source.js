async function install(){const page=await figma.getNodeByIdAsync('0:1');if(!page||page.name!=='GosTek · Макеты'||figma.root.name!=='GosTek — Графит и янтарь')throw Error('Проверьте файл и страницу');await figma.setCurrentPageAsync(page);
const ref=await figma.getNodeByIdAsync('31:5');if(!ref||ref.parent.id!==page.id)throw Error('Не найдена исходная доска');
const title='GosTek · Новый персонаж / 10 состояний';
const ink='#1B283B',paper='#FFFAEE',red='#DF473C',gold='#FFC347',blue='#405779',white='#FFFFFF'
const p=(d,f='none',w=5,s=ink)=>'<path d="'+d+'" fill="'+f+'" stroke="'+s+'" stroke-width="'+w+'"/>',l=(d,w=5,s=ink)=>p(d,'none',w,s),e=(x,y,r,h=r,f=ink,w=0)=>'<ellipse cx="'+x+'" cy="'+y+'" rx="'+r+'" ry="'+h+'" fill="'+f+'" stroke="'+ink+'" stroke-width="'+w+'"/>',r=(x,y,w,h,f,b=5,a=6)=>'<rect x="'+x+'" y="'+y+'" width="'+w+'" height="'+h+'" rx="'+a+'" fill="'+f+'" stroke="'+ink+'" stroke-width="'+b+'"/>',g=(id,c,t='')=>'<g id="'+id+'" transform="'+t+'">'+c+'</g>',hand=(x,y)=>e(x,y,9,11,paper,4),arm=d=>l(d,14),txt=(x,y,t,size,f=ink)=>'<text x="'+x+'" y="'+y+'" font-family="Inter, Arial" font-size="'+size+'" font-weight="600" fill="'+f+'">'+t+'</text>'
const names=['Фирменный','С закладкой','Приветствие','Подсказка','Создание','Инспектор','Готово!','Помощь','Загрузка','Идея']
const bag=arm('M174 154Q198 155 197 179')+r(187,168,20,16,blue,4)+r(176,176,42,33,'#344760',5)
const sheet=p('M0 0H42L56 14V72H0Z',paper,4)+p('M42 0V14H56','#DDD8CE',3)
const palm=p('M202 153Q209 143 218 143Q225 145 217 152Q234 155 230 164Q226 174 205 165Q199 161 202 153Z',paper,4)
const order=[2,7,4,8,9,6]
function model(i){
const suit='#273952', skin='#FFFBEF', black='#111C30', glove=d=>p(d,skin,4.5,black), curve=(d,w=4)=>l(d,w,black), sleeve=d=>curve(d,18)
let base=e(157,259,87,12,'#DEDACC')+curve('M130 211V244M185 211V244',19)+e(124,246,20,9,black)+e(190,246,20,9,black)
let body=p('M88 30H193L233 68V209Q233 212 229 212H87Q83 212 83 208V34Q83 30 88 30Z',skin,7,black)+p('M193 30V65Q193 68 197 68H233','#F3EEDF',6,black)+p('M83 162H233V208Q233 212 229 212H87Q83 212 83 208Z',suit,6.5,black)+p('M122 162Q158 218 194 162Z',white,5,black)+p('M152 163H164L166 169L163 174L167 186L158 191L149 186L153 174L150 169Z','#C92B30',4,black)+curve('M153 174H163',3)+e(158,198,2.8,2.8,i===9||i===6?white:'#A2AAB5')+([9,6].includes(i)?e(158,205,2.8,2.8,white):'')
let face=curve(i===4?'M112 81Q123 75 136 77M178 77Q190 75 203 81':'M111 81Q127 72 143 79M172 79Q189 72 205 81',6)+curve('M150 104Q158 100 166 104',6)
for(let x of [128,188])face+=r(x-23,89,46,33,'#FFFEFA',6.5,10)+e(x-(i===4?2:0),i===4?109:105,7,7,black)
face+=[2,9].includes(i)?p('M138 134H178Q158 165 138 134Z',black,3,black)+e(158,142,7.5,2.6,red):i===6?p('M138 132H178C177 155 139 155 138 132Z',white,4,black)+p('M139 137L151 140L140 141ZM177 137L165 140L176 141Z',black,0):curve(i===8?'M141 134Q158 146 175 134':'M144 135Q158 145 173 135',5)
let a='',b='',under=''
if(i===2||i===9)b=sleeve('M225 175Q246 176 252 198')+g('Портфель',r(229,196,47,44,suit,6,6),'rotate(-3 252 218)')
if(i===2)a=sleeve('M82 164Q44 152 29 104')+e(27,97,14.5,14,skin,6.5)
if(i===7){
a=sleeve('M85 171L44 178')+g('Справка',glove('M0 0H52L70 18V89H0Z')+glove('M52 0V18H70Z')+curve('M23 29C23 15 43 15 43 27C43 36 33 35 33 43',7)+e(33,52,4)+txt(7,76,'Справка',14)+e(-1,49,11,13,skin,5),'translate(28 128) rotate(-12)')
b=sleeve('M231 164Q246 184 270 186')+glove('M266 184C268 174 276 176 283 171C293 165 296 175 287 181C296 183 306 188 303 197C300 207 283 205 273 199Q263 193 266 184Z')}
if(i===4){
under=sleeve('M93 170L61 188')
a=glove('M56 175C40 177 48 207 63 200C75 194 67 171 56 175Z')
a=p('M53 145L119 147L143 223L78 221Z','#E8C398',4.5,black)+p('M67 141H75C76 130 88 130 91 142H101L105 153L70 152Z','#A6B5CC',3.5,black)+e(84,141,2.3)+a
b=p('M232 165C226 201 194 204 168 190L175 177Q198 185 212 171',suit,5,black)+g('Ручка',p('M132 185L185 141C191 137 198 145 193 150L137 195Z','#699FD6',4,black)+curve('M179 146L186 154',3))+glove('M147 176C148 165 160 160 170 166C182 173 180 191 171 192C160 193 152 187 155 178Q146 182 147 176Z')
}
if(i===8){
a=p('M83 162C64 180 69 202 107 205L109 191Q82 187 83 162ZM233 162C252 180 247 202 209 205L207 191Q234 187 233 162Z',suit,5,black)+glove('M117 152H180L199 171V239H117Z')+glove('M180 152V171H199Z')+curve('M158 205V180M147 191L158 180L169 191M140 204V216H176V204',5)
b=glove('M117 183C101 183 98 211 117 210C132 210 134 189 117 190Z')+glove('M199 183C215 183 218 211 199 210C184 210 182 189 199 190Z')}
if(i===9){
a=sleeve('M83 165Q51 164 47 132')+glove('M45 100L44 87C43 78 54 76 55 86L58 109C68 115 62 134 49 135C35 137 27 130 25 114Q24 106 33 106Q34 100 40 101Z')+curve('M33 106C32 111 35 121 40 119L44 117M26 118Q30 127 37 121M45 100L46 107M58 109C43 102 38 117 51 117M46 117Q43 119 44 125',3.8)
b+=g('Лампочка',p('M-10 29C-10 17 -22 15 -22 0A22 22 0 0 1 22 0C22 15 10 17 10 29Z','#FFDC58',4,black)+l('M-4 28V6C-4 -2 -13 2 -8 6Q0 10 8 6C13 2 4 -2 4 6V28',2,'#D7A021')+e(0,40,7,5,'#AAB6CA',3)+r(-11,28,22,12,'#AAB6CA',3,3)+curve('M-10 34H10',3)+l('M-15 -4Q-13 -12 -6 -14',3,white)+l('M0 -30V-39M-22 -21L-28 -28M22 -21L28 -28M32 0H39M-32 0H-39',4,'#F9D653'),'translate(270 38) rotate(14)')}
if(i===6){
a=sleeve('M83 167Q64 181 43 163')+glove('M35 137C31 122 43 114 47 122C49 128 44 130 49 140C57 155 50 171 38 171C25 172 13 169 18 148C20 137 25 136 35 137Z')+curve('M35 137C43 138 43 147 37 147H29M37 147C43 147 42 156 37 156H28M37 156C43 156 40 166 34 166',4)
b=sleeve('M230 176L271 173')+g('Проверено',glove('M0 0H51L69 18V88H0Z')+glove('M51 0V18H69Z')+l('M11 20H37M11 30H53M11 40H38',4,'#ADB2BA')+l('M21 63L30 72L48 53',6,'#4EAE69')+e(69,49,10,14,skin,4.5),'translate(223 113) rotate(12)')}
return g('Персонаж',g('Опора',base)+under+g('Костюм',body)+g('Лицо',face)+g('Жест-слева',a)+g('Жест-справа',b),'translate(-6.4 4) scale(.8)')}


function draw(i){if(order.includes(i))return model(i)
let walk=i===8,smile=[2,9].includes(i),dx=i===3?5:i===4?-3:i===5?3:0,dy=i===4?4:i===9?-3:0
let back=e(120,219,69,10,'#DCD8CC')+(l('M98 178V209M142 178V209',15)+e(94,210,16,8)+e(146,210,16,8))

let body=p('M65 34H148L179 64V176Q179 181 174 181H66Q61 181 61 176V39Q61 34 65 34Z',paper,6)+p('M148 34V60Q148 64 152 64H179','#E6DFD0',5)+p('M61 141H179V176Q179 181 174 181H66Q61 181 61 176Z','#314664',5)+p('M91 141Q120 186 149 141Z',white,4)+p('M114 142H126L124 150L127 160L120 164L113 160L116 150Z',red,3)+l('M116 150H124',2)+e(120,170,2.6,2.6,white)+e(120,177,2.2,2.2,white)+l('M146 164H162',2.5,'#7085A0')
if(i===1)body+=p('M78 34H98V66L88 59L78 66Z',gold,4)
let face=l(i===5?'M82 76L108 81M132 79Q144 71 158 75':'M82 77Q94 70 107 75M133 75Q146 70 158 77',4.5)+l('M112 95Q120 91 128 95',5)
for(let x of [96,144])face+=r(x-18,84,36,26,white,5.5,8)+e(x+dx,97+dy,5.5)
face+=i===6?p('M105 117H135C133 135 107 135 105 117Z',white,3)+l('M107 122L113 123M133 122L127 123',1.6):smile?p('M105 119H135Q120 139 105 119Z',ink,3)+e(120,125,6,2.2,red):l(i===5?'M112 124Q119 120 126 123':'M108 119Q120 129 133 118',4)
let left=arm('M63 152Q43 158 49 180')+hand(50,181),right=bag
if(i===3)right=arm('M175 152Q198 156 200 131')+g('Указательный жест',p('M191 130C189 124 192 119 198 115Q201 113 206 112L225 106C233 104 236 113 228 116L213 121C218 122 219 127 216 130C218 134 215 138 212 138C212 147 201 146 196 142Q190 138 191 130Z',paper,4)+l('M213 121L208 123M197 118C203 114 212 121 206 127Q204 129 200 126Q195 130 198 134M206 127Q205 132 210 131L216 130M205 130C201 133 203 139 208 138H212M204 137Q200 141 204 145',3.1),'rotate(-3 201 129)')
if(i===5)right=arm('M175 156Q199 170 189 139')+l('M168 117L194 151',12)+e(151,97,29,29,'#C7E9FC',5)+e(151,97,23,23,white)+e(154,97,9)+l('M134 91Q136 85 142 83',4,'#B2D6EC')+hand(189,146)
return g('Опора',back)+g('Костюм',body)+g('Мимика',face)+g('Жест',left)+g('Предмет',right)}
const svg=(w,h,c)=>'<svg xmlns="http://www.w3.org/2000/svg" width="'+w+'" height="'+h+'" viewBox="0 0 '+w+' '+h+'" stroke-linecap="round" stroke-linejoin="round">'+c+'</svg>'
const existing=page.children.find(n=>n.name===title)
if(existing){
 const master=existing.children.find(n=>n.type==='COMPONENT'&&n.name==='GosTek / Подсказка')
 const dark=existing.children.find(n=>n.name==='Подсказка / Графит')
 if(!master||!dark)throw Error('Не найдены обе версии Подсказки')
 const targets=[master.children[0],dark]
 const groups=targets.map(t=>t.children.find(n=>n.name==='Предмет'||n.name==='Указательный жест'))
 if(groups.some(n=>!n))throw Error('Слой руки не найден')
 const fresh=[]
 try{
 for(let i=0;i<2;i++){
 let source=svg(240,240,draw(3))
 if(i)source=source.split('#1B283B').join('#495D79')
 const tmp=figma.createNodeFromSvg(source)
 fresh.push(tmp)
 if(i)tmp.rescale(.42)
 const handLayer=tmp.children.find(n=>n.name==='Предмет')
 if(!handLayer)throw Error('Не найдена новая кисть')
 const x=handLayer.x,y=handLayer.y
 targets[i].appendChild(handLayer);handLayer.x=x;handLayer.y=y;handLayer.name='Указательный жест'
 fresh.push(handLayer)
 }
 }catch(err){for(const n of fresh)if(!n.removed)n.remove();throw err}
 for(const n of groups)n.remove()
 fresh[0].remove();fresh[2].remove()
 figma.viewport.scrollAndZoomIntoView([master]);return 'Подсказка обновлена · 2 версии'
}
const board=figma.createFrame();board.name=title;board.resize(1440,928);board.x=ref.x;board.y=Math.max(...page.children.filter(n=>n.id!==board.id&&n.x<ref.x+1440&&n.x+n.width>ref.x).map(n=>n.y+n.height))+96; board.fills=[{type:'SOLID',color:{r:.94,g:.94,b:.92}}];
const font={family:'Inter',style:'Semi Bold'};await figma.loadFontAsync(font);
function label(t,x,y,s){let n=figma.createText();board.appendChild(n);n.fontName=font;n.fontSize=s;n.characters=t;n.x=x;n.y=y}
label('GosTek   /   Персонаж',42,24,30);label('10 состояний   •   48 px',1180,34,17)
function box(x,y,w,h,dark){let n=figma.createRectangle();board.appendChild(n);n.resize(w,h);n.x=x;n.y=y;n.cornerRadius=18;n.fills=[{type:'SOLID',color:dark?{r:.08,g:.11,b:.16}:{r:1,g:1,b:1}}]}
box(40,779,1360,126,true)
let ids=[];for(let i=0;i<10;i++){let x=40+i%5*274,y=88+Math.floor(i/5)*344;box(x,y,264,332,false);label(names[i],x+21,y+281,19);let c=figma.createComponent();board.appendChild(c);c.resize(240,240);c.fills=[];c.name='GosTek / '+names[i];c.x=x+12;c.y=y+22;let v=figma.createNodeFromSvg(svg(240,240,draw(i)));c.appendChild(v);v.x=0;v.y=0;v.name=names[i];ids.push(c.id);let m=c.createInstance();board.appendChild(m);m.rescale(.2);m.x=x+201;m.y=y+270;let d=figma.createNodeFromSvg(svg(240,240,draw(i).split('#1B283B').join('#495D79').split('#111C30').join('#495D79')));board.appendChild(d);d.rescale(.42);d.x=58+i*136;d.y=792;d.name=names[i]+' / Графит'}figma.viewport.scrollAndZoomIntoView([board]);return ids.length}
install().then(count=>figma.closePlugin(typeof count==='string'?count:'Создано компонентов: '+count)).catch(error=>figma.closePlugin(String(error)))
