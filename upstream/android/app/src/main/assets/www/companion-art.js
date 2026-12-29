// Static illustrations shared by the panel and desktop preview.
const svg=(body,cls='',box='0 0 120 96')=>`<svg class="${cls}" viewBox="${box}" aria-hidden="true" xmlns="http://www.w3.org/2000/svg">${body}</svg>`;
const g=(s,c='#264137',w=2.7)=>`<g stroke="${c}" stroke-width="${w}" stroke-linejoin="round" stroke-linecap="round" fill="none">${s}</g>`;
const sparkle=(x,y,m=1,c='#ebac43')=>`<path transform="translate(${x} ${y}) scale(${m})" d="M0-10Q1-1 8 0Q1 1 0 10Q-1 1-8 0Q-1-1 0-10" fill="${c}"/>`;
const ellipse=(c)=>`<ellipse cx="61" cy="84" rx="40" ry="5" fill="${c}" opacity=".22"/>`;
function burgerIcon(level=4){
 const shell='#523528',s=level>=4;
 return svg(ellipse('#935215')+g(
 `<path fill="#ffaf48" d="M24 65Q25 81 38 81H82Q95 81 96 65Z"/><path d="M32 72q3 4 12 4h30" stroke="#ffdb79"/>
`+(level>=1?`<path fill="#a05531" d="M29 53h62q10 1 7 9q-1 7-11 7H32Q22 69 22 61Q21 54 29 53Z"/>`:'')+
 (level>=2?`<path fill="#ffdc56" d="M22 53l13 5 8 6 16-6 22 2 14-10-67-1Z"/><path fill="#e76342" d="M29 44q-6 0-6 6t7 5l58 1q11 0 9-7q-1-5-9-5Z"/>`:'')+
 (level>=3?`<path fill="#85bc54" d="M25 36l66 1q12 1 11 9-2 8-13 4-9-6-17 0-7 4-14-1-9-6-18 0-9 6-17 0-10-6 2-13Z"/>`:'')+
 (s?`<path fill="#ffba50" d="M22 37Q26 11 59 11Q93 11 98 37Q99 42 94 42H27Q21 42 22 37Z"/>
 <path d="M30 29Q39 16 60 16" stroke="#ffda81" stroke-width="4"/>
 <path stroke="#ffefbc" stroke-width="3" d="M41 29l3-2m9-5 3 1m11-3 3 2m-12 9 3-2m15 2 3-1"/>`:
 `<path d="M23 34Q28 11 59 11Q90 11 97 34Z" stroke="#fbdf9a" opacity=".8" stroke-width="2" stroke-dasharray="4 5"/>`),shell)+sparkle(105,21,.9,'#f5be46')+sparkle(14,34,.55,'#fff3a5')+sparkle(99,73,.48,'#ffe290'),'art burger');
}
function smallArt(i){
 if(i===0)return burgerIcon();
 if(i===6)return svg(ellipse('#365345')+g(`<path fill="#93c8c3" d="M53 62h14v14H53z"/><path d="M35 77h50" stroke-width="6" stroke="#daffd5"/><rect x="15" y="12" width="90" height="54" rx="9" fill="#92cebd"/><rect x="21" y="18" width="78" height="41" rx="5" fill="#254044"/><path d="M53 25L77 38 53 52Z" fill="#e0fc91" stroke="#e0fc91"/>`)+sparkle(103,16,.76,'#ffe19a'),'art');
 const drawings=[
 '',
 g(`<g transform="rotate(9 64 48)"><rect x="35" y="13" width="57" height="67" rx="7" fill="#f5b460"/></g>
 <g transform="rotate(-9 55 45)"><rect x="26" y="13" width="58" height="67" rx="7" fill="#fff3d2"/><path d="M27 30h56V19q0-6-7-6H33q-6 0-6 6Z" fill="#ff9360"/><path d="M40 9v11M69 9v11" stroke-width="5"/><path stroke="#8f7d65" d="M50 43h20M50 56h13M37 68h26"/><path d="M34 41l4 4 6-8M34 54l4 4 6-8" stroke="#338a61" stroke-width="3.8"/></g>
 <circle cx="87" cy="61" r="20" fill="#d5f88c"/><path d="m77 61 7 7 13-15" stroke="#246346" stroke-width="5.5"/>`,'#674433')+sparkle(102,25,.75,'#fe925b')+sparkle(14,54,.52,'#f6ad50'),
 g(`<g transform="rotate(-10 60 48)"><rect x="20" y="25" width="80" height="54" rx="8" fill="#9884de"/><rect x="20" y="21" width="80" height="54" rx="8" fill="#c1b2ff"/>
 <rect x="27" y="27" width="66" height="33" rx="4" fill="#f9ecff"/><path d="M28 34H92M28 40H92" stroke="#f59ba8" stroke-width="4"/><rect x="36" y="39" width="48" height="16" rx="8" fill="#493d68"/><circle cx="46" cy="47" r="6" fill="#fff4cc"/><circle cx="74" cy="47" r="6" fill="#fff4cc"/><path fill="#8274b6" d="M38 74l4-10h36l4 10Z"/><path d="M27 68h1m64 0h1" stroke-width="4"/></g>
 <path d="M80 23V9l17-4v12" stroke-width="4"/><ellipse cx="76" cy="23" rx="6" ry="4" fill="#ffe787"/><ellipse cx="93" cy="18" rx="6" ry="4" fill="#ffe787"/>`,'#3b3659')+sparkle(17,24,.87,'#ad80dc')+sparkle(104,67,.68,'#ffae69'),
 g(`<g transform="rotate(8 76 46)"><rect x="48" y="14" width="53" height="54" rx="7" fill="#e7fff7"/><path d="M56 27h35M58 40h3" stroke="#458779"/><path d="M65 54l10-13 6 3 12-13" stroke-width="4" stroke="#26a88d"/></g>
 <path d="M32 28v15L16 69q-5 12 7 12h42q13 0 7-12L55 43V28Z" fill="#effffe"/><rect x="27" y="21" width="33" height="9" rx="4" fill="#9be7d5"/>
 <path d="M25 58q9-4 17 0t22-1l8 13q6 11-7 11H23Q11 81 16 70Z" fill="#42c7ac"/><circle cx="33" cy="68" r="4" fill="#c5fff1" stroke="none"/><circle cx="54" cy="74" r="3" fill="#c5fff1" stroke="none"/><path d="M43 38h10M46 46h9"/>`,'#204b4b')+sparkle(94,74,.93,'#31ac94')+sparkle(18,19,.63,'#ffa95d'),
 g(`<g transform="rotate(8 68 47)"><rect x="36" y="15" width="66" height="49" rx="8" fill="#83b6ed"/><path d="M37 27h64M47 21h1m6 0h1m6 0h1"/></g>
 <g transform="rotate(-7 55 56)"><rect x="17" y="30" width="68" height="48" rx="7" fill="#f2f8ff"/><path d="M18 42h66v-5q0-7-7-7H24q-6 0-6 7Z" fill="#749ee6"/><path d="M26 36h1m5 0h1m5 0h1"/><rect x="25" y="49" width="19" height="20" rx="4" fill="#a1d6f6"/><path d="M51 52h22M51 60h13" stroke="#6287bd"/></g>
 <path d="M70 48l6 34 8-9 10 10 6-6-10-10 12-5Z" fill="#ffdc72"/>`,'#293f60')+sparkle(17,20,.67,'#79acdf')+sparkle(105,33,.55,'#ffc557'),
 g(`<path d="M11 72Q32 47 69 37T111 31" stroke="#7296c2" stroke-width="2" stroke-dasharray="4 6"/>
 <path d="M29 81q44-33 79-10Q89 86 55 86Z" fill="#73bfc1" stroke="#345571"/><path d="M46 78q33-17 55-7" stroke="#d7ffff"/>
 <g transform="rotate(-27 62 41)"><path d="M17 40h88" stroke-width="5"/><rect x="12" y="25" width="31" height="30" rx="2" fill="#5f83ca"/><rect x="79" y="25" width="31" height="30" rx="2" fill="#5f83ca"/><path d="M12 40h31m36 0h31M22 25v30m11-30v30m56-30v30m11-30v30" stroke="#bbd9ff" stroke-width="1.7"/><rect x="50" y="22" width="21" height="35" rx="6" fill="#f4fbff"/><path d="M50 30h21M50 48h21" stroke-width="4" stroke="#fea659"/><path d="M47 18q13-18 27 0Z" fill="#bfe8ff"/><path d="M61 18v4m0 35v9m-6 0h12"/></g>`,'#293f60')+sparkle(17,30,.95,'#ffcd61')+sparkle(87,53,.72,'#fff2b2')
 ];
 return svg(ellipse('#3c564f')+drawings[i],'art');
}
function sky(){
 const stars=Array.from({length:36},(_,i)=>`<circle cx="${i*53%226}" cy="${(i*i*71+8)%95}" r="${i%6===0?1.4:.65}" opacity="${.35+i%6*.12}"/>`).join('');
 return svg(`<g fill="#f4fdff">${stars}</g><ellipse cx="133" cy="175" rx="138" ry="105" fill="#355675" stroke="#8de0e7" stroke-width="2"/><path fill="none" stroke="#568398" stroke-width="5" d="M15 127Q95 45 221 97"/><path d="M1 92Q102-41 217 83" fill="none" stroke="#c2ede9" stroke-width="1.5" stroke-dasharray="4 5"/><g transform="translate(50 5) scale(.79) rotate(-2 65 42)">${smallArt(5).replace(/^.*?<svg[^>]+>/,'').replace(/<\/svg>$/,'').replace(/<path d="M11 72.*?<g transform="rotate\(-27/,'<g transform="rotate(-27').replace(/<ellipse[^>]+\/>/,'')}</g>${sparkle(187,22,.55,'#f6d190')}`,'skyArt','0 0 220 106');
}
export {smallArt,burgerIcon,sky};
