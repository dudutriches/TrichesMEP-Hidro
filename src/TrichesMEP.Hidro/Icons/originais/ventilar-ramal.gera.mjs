// Ícone do botão Ventilar Ramal, no estilo do ícone final do One Click (final/icone.xaml): tubos cinza grossos, bolsas
// azuis largas, cores chapadas e contornos finos, cursor azul com halo branco.
// Cena: ramal de esgoto cinza na diagonal; tê azul no meio com a boca subindo a 45°; joelho de 45° e o tubo de
// ventilação cinza indo para trás; o cursor clica no tê, com os traços de clique.
// Projeção isométrica: X desce para a direita, Y desce para a esquerda (vem para o observador), Z sobe.
// Uso: node gera.mjs   (grava icone.xaml; depois ..\render.ps1 -Xaml icone.xaml -Saida .)
import { writeFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'

const aqui = dirname(fileURLToPath(import.meta.url))
const C = Math.sqrt(3) / 2
const OX = 236, OY = 300
const f = n => String(Math.round(n * 10) / 10)
const P = (x, y, z = 0) => [OX + C * (x - y), OY + 0.5 * (x + y) - z]
const pt = p => `${f(p[0])},${f(p[1])}`
const soma = (a, b) => a.map((v, i) => v + b[i])
const vezes = (a, k) => a.map(v => v * k)
const norm = a => { const n = Math.hypot(...a); return a.map(v => v / n) }
const out = []
const nota = t => out.push(`  <!-- ${t} -->`)

// Cores do ícone final do One Click.
const CINZA = '<GradientStop Offset="0" Color="#D6D3D7"/><GradientStop Offset="0.22" Color="#EAE7EB"/><GradientStop Offset="0.5" Color="#E0DDE1"/><GradientStop Offset="0.82" Color="#C8C5CA"/><GradientStop Offset="1" Color="#B9B7BC"/>'
const AZUL = '<GradientStop Offset="0" Color="#0338C7"/><GradientStop Offset="0.13" Color="#0A44EC"/><GradientStop Offset="0.32" Color="#0F4EFC"/><GradientStop Offset="0.66" Color="#0E4CFA"/><GradientStop Offset="0.88" Color="#0842E4"/><GradientStop Offset="1" Color="#0334BB"/>'
const MAT = {
  cinza: { stops: 'cinza', borda: '#A19FA5', face: '#D6D3D7', bordaFace: '#9B999E' },
  azul: { stops: 'azul', borda: '#022FAE', face: '#2460FF', bordaFace: '#022FAE' },
}

function path({ data, geom, fill, stroke, esp, extra = '' }) {
  const attr = (nome, v) => (v && !v.startsWith('<') ? ` ${nome}="${v}"` : '')
  const filho = (nome, v) => (v && v.startsWith('<') ? `<Path.${nome}>${v}</Path.${nome}>` : '')
  out.push(`  <Path${data ? ` Data="${data}"` : ''}${attr('Fill', fill)}${attr('Stroke', stroke)}${esp ? ` StrokeThickness="${f(esp)}"` : ''}${extra}>` +
    `${geom ? `<Path.Data>${geom}</Path.Data>` : ''}${filho('Fill', fill)}${filho('Stroke', stroke)}</Path>`)
}

// Degradê atravessando o tubo, do lado de cima (iluminado) para o de baixo.
function gradTubo(a, b, W, stops) {
  let dx = b[0] - a[0], dy = b[1] - a[1]
  const len = Math.hypot(dx, dy); dx /= len; dy /= len
  let nx = dy, ny = -dx
  if (ny > 1e-6 || (Math.abs(ny) <= 1e-6 && nx > 0)) { nx = -nx; ny = -ny }
  return `<LinearGradientBrush MappingMode="Absolute" StartPoint="${f(a[0] + nx * W)},${f(a[1] + ny * W)}" EndPoint="${f(a[0] - nx * W)},${f(a[1] - ny * W)}" GradientStops="{StaticResource ${stops}}"/>`
}

// Seção (elipse) de um tubo de raio W em C3, com o eixo na direção e3.
function secao(C3, e3, W, mat, tipo = 'grad', esp = 2.4) {
  const e = norm(e3), m = MAT[mat]
  const k = Math.max(0.12, Math.abs(e[0] + e[1] + e[2]) / Math.sqrt(3))
  const c = P(...C3), d = P(...soma(C3, e))
  const ang = Math.atan2(d[1] - c[1], d[0] - c[0]) * 180 / Math.PI
  const fill = tipo === 'grad' ? gradTubo(c, d, W, m.stops) : tipo === 'face' ? m.face : tipo
  path({ fill, stroke: tipo === 'face' ? m.bordaFace : m.borda, esp,
    geom: `<EllipseGeometry Center="${pt(c)}" RadiusX="${f(k * W)}" RadiusY="${f(W)}"><EllipseGeometry.Transform>` +
      `<RotateTransform Angle="${f(ang)}" CenterX="${f(c[0])}" CenterY="${f(c[1])}"/></EllipseGeometry.Transform></EllipseGeometry>` })
}

// Cilindro de A3 (ponta de trás) a B3 (ponta da frente), com a face de B3 opcional.
function cil(A3, B3, W, mat, { capA = true, faceB = null } = {}) {
  const e = soma(B3, vezes(A3, -1)), a = P(...A3), b = P(...B3)
  if (capA) secao(A3, e, W, mat)
  path({ data: `M ${pt(a)} L ${pt(b)}`, stroke: MAT[mat].borda, esp: 2 * W + 4.8 })
  path({ data: `M ${pt(a)} L ${pt(b)}`, stroke: gradTubo(a, b, W, MAT[mat].stops), esp: 2 * W })
  if (faceB) secao(B3, e, W, mat, faceB)
}

// ---- medidas ----
const WR = 30, BR = 42          // ramal DN 100 e corpo do tê
const WV = 22, BV = 32          // ventilação DN 50 e bolsas dela
const X = [1, 0, 0]
const boca = norm([0, -1, 1])   // perpendicular ao ramal, a 45° para cima e para trás
const vent = [0, -1, 0]         // depois do joelho, o tubo segue para trás, quase em nível
const K = vezes(boca, 74)       // centro do joelho, encaixado direto na boca do tê

nota('Ramal, metade de trás')
cil([-210, 0, 0], [-60, 0, 0], WR, 'cinza')
nota('Tubo de ventilação, saindo do joelho para trás, com a boca aberta')
cil(soma(K, vezes(vent, 200)), soma(K, vezes(vent, 30)), WV, 'cinza', { capA: false })
secao(soma(K, vezes(vent, 200)), vent, WV, 'cinza', 'face')
secao(soma(K, vezes(vent, 200)), vent, WV - 7, 'cinza', '#8F8D93', 1.4)
nota('Joelho de 45°: bolsa de saída, para trás')
cil(soma(K, vezes(vent, 44)), K, BV, 'azul')
nota('Corpo do tê')
cil([-66, 0, 0], [66, 0, 0], BR, 'azul', { faceB: 'face' })
nota('Boca do tê subindo a 45°, já com o joelho, e o nó do joelho')
cil([0, 0, 0], K, BV, 'azul', { capA: false })
secao(K, soma(boca, vent), BV + 1, 'azul', 'grad', 2.4)
nota('Ramal, metade da frente, com a boca aberta')
cil([66, 0, 0], [210, 0, 0], WR, 'cinza', { capA: false, faceB: 'face' })
secao([210, 0, 0], X, WR - 8, 'cinza', '#8F8D93', 1.6)

nota('Cursor azul com halo branco, clicando no tê pela frente-direita')
const [cx, cy] = P(30, 34, -4)
const seta = 'M 0,0 L 0,144.5 L 34,112.2 L 56.1,165.8 L 79.9,155.6 L 57.8,103.7 L 102,102 Z'
const desloca = `<Path.RenderTransform><TransformGroup><ScaleTransform ScaleX="1.05" ScaleY="1.05"/><TranslateTransform X="${f(cx)}" Y="${f(cy)}"/></TransformGroup></Path.RenderTransform>`
out.push(`  <Path Data="${seta}" Stroke="#FFFFFF" StrokeThickness="15" StrokeLineJoin="Round">${desloca}</Path>`)
out.push(`  <Path Data="${seta}" Stroke="#022FAE" StrokeThickness="3.5" StrokeLineJoin="Round"><Path.Fill><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Offset="0" Color="#1656FF"/><GradientStop Offset="1" Color="#0638D2"/></LinearGradientBrush></Path.Fill>${desloca}</Path>`)
path({ data: `M ${f(cx + 12)},${f(cy + 28)} L ${f(cx + 12)},${f(cy + 120)}`, stroke: '#FFFFFF', esp: 6.5, extra: ' StrokeStartLineCap="Round" StrokeEndLineCap="Round" Opacity="0.92"' })

const xaml = [
  '<!-- Ventilar Ramal: ramal cinza, tê azul com a boca a 45°, joelho de 45° e a ventilação; o cursor clica no tê.',
  '     Estilo do ícone final do One Click. Gerado por gera.mjs: não editar à mão. -->',
  '<Canvas xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" Width="512" Height="512">',
  '  <Canvas.Resources>',
  `    <GradientStopCollection x:Key="cinza">${CINZA}</GradientStopCollection>`,
  `    <GradientStopCollection x:Key="azul">${AZUL}</GradientStopCollection>`,
  '  </Canvas.Resources>', '',
  ...out,
  '</Canvas>', '',
].join('\n')
writeFileSync(join(aqui, 'icone.xaml'), xaml, 'utf8')
console.log(`icone.xaml: ${xaml.split('\n').length} linhas`)
