"""Gera os desenhos XAML dos icones das Ferramentas MEP em src/TrichesMEP.Hidro/Icons/originais/mep.

Projecao isometrica com o raio do tubo = 1. Tubo cinza, conexao azul, seta verde (movimento),
vermelha (remocao) e marinho (guias, declividade). tools/desenhar-icones-mep.ps1 exporta
estes estudos em artifacts/icones-mep-xaml. Uso: python -I tools/gerar-icones-mep.py [pasta de saida]
"""
import math, os, sys

SAIDA = sys.argv[1] if len(sys.argv) > 1 else os.path.join(
    os.path.dirname(os.path.abspath(__file__)), '..', 'src', 'TrichesMEP.Hidro', 'Icons', 'originais', 'mep')
V = (1 / math.sqrt(3),) * 3  # direcao do observador
COS30 = math.cos(math.radians(30))

def proj(p):
    x, y, z = p
    return ((y - x) * COS30, (x + y) * 0.5 - z)

def add(a, b): return tuple(i + j for i, j in zip(a, b))
def sub(a, b): return tuple(i - j for i, j in zip(a, b))
def mul(a, k): return tuple(i * k for i in a)
def dot(a, b): return sum(i * j for i, j in zip(a, b))
def cross(a, b): return (a[1]*b[2]-a[2]*b[1], a[2]*b[0]-a[0]*b[2], a[0]*b[1]-a[1]*b[0])
def norm(a):
    n = math.sqrt(dot(a, a)); return mul(a, 1 / n)

def base(d):
    d = norm(d)
    ref = (0, 0, 1) if abs(d[2]) < 0.9 else (1, 0, 0)
    u = norm(cross(d, ref)); v = cross(d, u)
    return u, v

def circulo(c, d, r, n=36):
    u, v = base(d)
    return [proj(add(c, add(mul(u, r * math.cos(2*math.pi*k/n)), mul(v, r * math.sin(2*math.pi*k/n))))) for k in range(n)]

def casco(pts):
    pts = sorted(set((round(x, 4), round(y, 4)) for x, y in pts))
    def lado(o, a, b): return (a[0]-o[0])*(b[1]-o[1]) - (a[1]-o[1])*(b[0]-o[0])
    baixo, cima = [], []
    for p in pts:
        while len(baixo) >= 2 and lado(baixo[-2], baixo[-1], p) <= 0: baixo.pop()
        baixo.append(p)
    for p in reversed(pts):
        while len(cima) >= 2 and lado(cima[-2], cima[-1], p) <= 0: cima.pop()
        cima.append(p)
    return baixo[:-1] + cima[:-1]

CINZA = dict(stops=[(0, '#FCFCFE'), (0.45, '#E7E6EB'), (1, '#A6A5B0')], borda='#76757F',
             tampa='#DCDBE2', furo='#8E8D98')
AZUL = dict(stops=[(0, '#6A92FF'), (0.42, '#1F51EA'), (1, '#0A2B99')], borda='#061C6E',
            tampa='#3B69F5', furo='#0A2B99')
VERDE, VERMELHO, MARINHO = '#13A04F', '#E0262B', '#16307E'
BORDA = 0.17

def pts_txt(pts): return ' '.join('%.2f,%.2f' % p for p in pts)

class Icone:
    def __init__(self):
        self.objetos = []   # (profundidade, xaml_borda, xaml_preenchimento, xaml_tampa)
        self.sobre = []     # camadas 2D por cima
        self.todos = []

    def tubo(self, centros, r, cor, tampas=(True, True), furo=True, prof=None):
        bordas, fills = [], []
        for a, b in zip(centros, centros[1:]):
            d = sub(b, a)
            h = casco(circulo(a, d, r) + circulo(b, d, r))
            self.todos += h
            pa, pb = proj(a), proj(b)
            ax = (pb[0]-pa[0], pb[1]-pa[1]); la = math.hypot(*ax) or 1
            n2 = (-ax[1]/la, ax[0]/la) if la > 1e-6 else (-1, 0)
            if la < 1e-6: n2 = (-0.7, -0.7)
            if n2[0]*-0.45 + n2[1]*-1 < 0: n2 = (-n2[0], -n2[1])
            m = ((pa[0]+pb[0])/2, (pa[1]+pb[1])/2)
            ext = max((p[0]-m[0])*n2[0] + (p[1]-m[1])*n2[1] for p in h)
            s = (m[0]+n2[0]*ext, m[1]+n2[1]*ext); e = (m[0]-n2[0]*ext, m[1]-n2[1]*ext)
            stops = ''.join('<GradientStop Offset="%g" Color="%s"/>' % st for st in cor['stops'])
            pincel = ('<LinearGradientBrush MappingMode="Absolute" StartPoint="%.2f,%.2f" EndPoint="%.2f,%.2f">%s'
                      '</LinearGradientBrush>' % (s[0], s[1], e[0], e[1], stops))
            bordas.append('<Polygon Points="%s" Stroke="%s" StrokeThickness="%.2f" StrokeLineJoin="Round"/>'
                          % (pts_txt(h), cor['borda'], 2 * BORDA))
            fills.append('<Polygon Points="%s" StrokeThickness="0.06"><Polygon.Fill>%s</Polygon.Fill>'
                         '<Polygon.Stroke>%s</Polygon.Stroke></Polygon>' % (pts_txt(h), pincel, pincel))
        caps = []
        for i, (ponta, vizinho) in enumerate(((centros[0], centros[1]), (centros[-1], centros[-2]))):
            fora = sub(ponta, vizinho)
            if tampas[i] and dot(fora, V) > 0:
                caps.append('<Polygon Points="%s" Fill="%s" Stroke="%s" StrokeThickness="%.2f" StrokeLineJoin="Round"/>'
                            % (pts_txt(circulo(ponta, fora, r)), cor['tampa'], cor['borda'], BORDA))
                if furo:
                    caps.append('<Polygon Points="%s" Fill="%s"/>' % (pts_txt(circulo(ponta, fora, r * 0.74)), cor['furo']))
        c = mul(tuple(map(sum, zip(*centros))), 1 / len(centros))
        self.objetos.append((dot(c, V) if prof is None else prof, bordas, fills, caps))

    def cano(self, a, b, tampas=(True, True), prof=None):
        self.tubo([a, b], 1.0, CINZA, tampas, prof=prof)

    def luva(self, boca, d, comp=1.3, prof=None):
        """Bolsa azul que comeca na boca e entra 'comp' na direcao d."""
        self.tubo([boca, add(boca, mul(norm(d), comp))], 1.28, AZUL, prof=prof)

    def cotovelo(self, k, d1, d2, R=1.5, reto=0.35, bolsa=1.0):
        d1, d2 = norm(d1), norm(d2)
        s = sub(k, mul(d1, R)); o = add(s, mul(d2, R))
        arco = [add(o, add(mul(d2, -R*math.cos(t)), mul(d1, R*math.sin(t))))
                for t in [math.pi/2*i/14 for i in range(15)]]
        ini = sub(s, mul(d1, reto)); fim = add(arco[-1], mul(d2, reto))
        self.tubo([ini] + arco + [fim], 1.12, AZUL, tampas=(False, False))
        b1 = sub(ini, mul(d1, bolsa)); b2 = add(fim, mul(d2, bolsa))
        self.luva(b1, d1, bolsa + 0.15); self.luva(b2, mul(d2, -1), bolsa + 0.15)
        return b1, b2  # bocas

    def te(self, o, dm, db, h=2.4, bolsa=1.0):
        dm, db = norm(dm), norm(db)
        self.tubo([sub(o, mul(dm, h - bolsa)), add(o, mul(dm, h - bolsa))], 1.12, AZUL, tampas=(False, False))
        self.tubo([o, add(o, mul(db, h - bolsa))], 1.12, AZUL, tampas=(False, False))
        bocas = (sub(o, mul(dm, h)), add(o, mul(dm, h)), add(o, mul(db, h)))
        self.luva(bocas[0], dm, bolsa + 0.15); self.luva(bocas[1], mul(dm, -1), bolsa + 0.15)
        self.luva(bocas[2], mul(db, -1), bolsa + 0.15)
        return bocas

    # ---- camadas 2D ----
    def _seta2d(self, a, b, larg, cor, cabeca=True):
        dx, dy = b[0]-a[0], b[1]-a[1]; l = math.hypot(dx, dy); ux, uy = dx/l, dy/l; nx, ny = -uy, ux
        hc = larg * 1.7 if cabeca else 0
        w = larg / 2; W = larg * 1.25
        c = (b[0]-ux*hc, b[1]-uy*hc)
        pts = [(a[0]+nx*w, a[1]+ny*w), (c[0]+nx*w, c[1]+ny*w), (c[0]+nx*W, c[1]+ny*W), b,
               (c[0]-nx*W, c[1]-ny*W), (c[0]-nx*w, c[1]-ny*w), (a[0]-nx*w, a[1]-ny*w)]
        self._poli(pts, cor)

    def _poli(self, pts, cor):
        self.todos += pts
        self.sobre.append('<Polygon Points="%s" Fill="%s" Stroke="#FFFFFF" StrokeThickness="0.45" StrokeLineJoin="Round"/>'
                          % (pts_txt(pts), cor))

    def seta(self, a, b, cor=VERDE, larg=0.95):
        self._seta2d(proj(a), proj(b), larg, cor)

    def arco(self, c, u, v, R, t0, t1, cor=VERDE, larg=0.8, duas=False):
        n = max(8, int(abs(t1 - t0) / 0.08))
        pts = [proj(add(c, add(mul(norm(u), R*math.cos(t)), mul(norm(v), R*math.sin(t)))))
               for t in [t0 + (t1-t0)*i/n for i in range(n+1)]]
        # corta o fim para a cabeca da seta
        def cabeca(lista):
            fim = lista[-1]; acum = 0; i = len(lista) - 1
            while i > 0 and acum < larg * 1.7:
                acum += math.hypot(lista[i][0]-lista[i-1][0], lista[i][1]-lista[i-1][1]); i -= 1
            return lista[:i+1], lista[i], fim
        corpo = pts
        cabecas = []
        corpo, a, b = cabeca(corpo); cabecas.append((a, b))
        if duas:
            r = list(reversed(corpo)); r, a, b = cabeca(r); corpo = list(reversed(r)); cabecas.append((a, b))
        self.todos += pts
        pontas = []
        for a, b in cabecas:
            dx, dy = b[0]-a[0], b[1]-a[1]; l = math.hypot(dx, dy); ux, uy = dx/l, dy/l
            a = (b[0]-ux*larg*1.7, b[1]-uy*larg*1.7); W = larg * 1.25
            tri = [(a[0]-uy*W, a[1]+ux*W), b, (a[0]+uy*W, a[1]-ux*W)]
            # a cabeca e o contorno branco (0.45 de cada lado) passam da linha central: entram no enquadramento
            self.todos += [(p[0]+ox, p[1]+oy) for p in tri for ox in (-0.45, 0.45) for oy in (-0.45, 0.45)]
            pontas.append(((a[0]+ux*0.3, a[1]+uy*0.3), pts_txt(tri)))
        # o corpo vai ate a base de cada cabeca, para nao abrir fresta entre os dois
        corpo = ([pontas[1][0]] if duas else []) + corpo + [pontas[0][0]]
        d = 'M ' + ' L '.join('%.2f,%.2f' % p for p in corpo)
        linha = ('<Path Data="%s" Stroke="%%s" StrokeThickness="%%.2f" StrokeLineJoin="Round" '
                 'StrokeStartLineCap="Flat" StrokeEndLineCap="Flat"/>' % d)
        self.sobre.append(linha % ('#FFFFFF', larg + 0.9))
        for _, tri in pontas:
            self.sobre.append('<Polygon Points="%s" Fill="#FFFFFF" Stroke="#FFFFFF" StrokeThickness="0.9" '
                              'StrokeLineJoin="Round"/>' % tri)
        self.sobre.append(linha % (cor, larg))
        for _, tri in pontas:
            self.sobre.append('<Polygon Points="%s" Fill="%s"/>' % (tri, cor))

    def tracejado(self, pts3d, cor=MARINHO, larg=0.32, fechado=False):
        pts = [proj(p) for p in pts3d]
        self.todos += pts
        d = 'M ' + ' L '.join('%.2f,%.2f' % p for p in pts) + (' Z' if fechado else '')
        self.sobre.append('<Path Data="%s" Stroke="%s" StrokeThickness="%.2f" StrokeDashArray="2.2 1.6" '
                          'StrokeDashCap="Round" StrokeLineJoin="Round"/>' % (d, cor, larg))

    def fantasma(self, a, b, r=1.0):
        """Contorno tracejado de um tubo (posicao alvo ou parte aparada)."""
        d = sub(b, a)
        h = casco(circulo(a, d, r) + circulo(b, d, r))
        self.todos += h
        self.sobre.insert(0, '<Polygon Points="%s" Fill="#33FFFFFF" Stroke="%s" StrokeThickness="0.32" '
                          'StrokeDashArray="2.2 1.6" StrokeDashCap="Round" StrokeLineJoin="Round"/>' % (pts_txt(h), MARINHO))

    def declive(self, c3, w=4.4, h=2.0):
        """Triangulo de declividade, alinhado a tela."""
        c = proj(c3)
        self._poli([(c[0]-w/2, c[1]+h/2), (c[0]+w/2, c[1]+h/2), (c[0]+w/2, c[1]-h/2)], MARINHO)

    def mais(self, c3, tam=1.8, cor=VERDE):
        c = proj(c3); w = 0.6
        self._poli([(c[0]-w, c[1]-tam), (c[0]+w, c[1]-tam), (c[0]+w, c[1]-w), (c[0]+tam, c[1]-w), (c[0]+tam, c[1]+w),
                    (c[0]+w, c[1]+w), (c[0]+w, c[1]+tam), (c[0]-w, c[1]+tam), (c[0]-w, c[1]+w), (c[0]-tam, c[1]+w),
                    (c[0]-tam, c[1]-w), (c[0]-w, c[1]-w)], cor)

    def xis(self, c3, tam=1.6, cor=VERMELHO):
        c = proj(c3); w = 0.55
        for sx in (1, -1):
            a = (c[0]-tam, c[1]-sx*tam); b = (c[0]+tam, c[1]+sx*tam)
            dx, dy = b[0]-a[0], b[1]-a[1]; l = math.hypot(dx, dy); nx, ny = -dy/l*w, dx/l*w
            self._poli([(a[0]+nx, a[1]+ny), (b[0]+nx, b[1]+ny), (b[0]-nx, b[1]-ny), (a[0]-nx, a[1]-ny)], cor)

    def texto(self, c3, txt, tam=3.2, cor=MARINHO):
        c = proj(c3)
        w = tam * 0.62 * len(txt); h = tam * 1.25
        self.todos += [(c[0]-w/2, c[1]-h/2), (c[0]+w/2, c[1]+h/2)]
        self.sobre.append('<Canvas Canvas.Left="%.2f" Canvas.Top="%.2f"><TextBlock Text="%s" FontFamily="Segoe UI" '
                          'FontWeight="Bold" FontSize="%.2f" Foreground="%s"><TextBlock.RenderTransform>'
                          '<TranslateTransform X="%.2f" Y="%.2f"/></TextBlock.RenderTransform></TextBlock></Canvas>'
                          % (c[0], c[1], txt, tam, cor, -w/2, -h/2 - tam*0.05))

    def chave(self, c3, tam=3.0, ang=-45):
        """Chave de boca em silhueta."""
        c = proj(c3); s = tam / 3.0
        self.todos += [(c[0]-tam*1.6, c[1]-tam*1.6), (c[0]+tam*1.6, c[1]+tam*1.6)]
        geo = ('<CombinedGeometry GeometryCombineMode="Union"><CombinedGeometry.Geometry1>'
               '<CombinedGeometry GeometryCombineMode="Exclude"><CombinedGeometry.Geometry1>'
               '<EllipseGeometry Center="0,0" RadiusX="%.2f" RadiusY="%.2f"/></CombinedGeometry.Geometry1>'
               '<CombinedGeometry.Geometry2><RectangleGeometry Rect="%.2f,%.2f,%.2f,%.2f"/></CombinedGeometry.Geometry2>'
               '</CombinedGeometry></CombinedGeometry.Geometry1><CombinedGeometry.Geometry2>'
               '<RectangleGeometry Rect="%.2f,%.2f,%.2f,%.2f" RadiusX="%.2f" RadiusY="%.2f"/></CombinedGeometry.Geometry2>'
               '</CombinedGeometry>' % (2.2*s, 2.2*s, -0.9*s, -2.5*s, 1.8*s, 2.6*s,
                                        -0.85*s, 1.2*s, 1.7*s, 6.2*s, 0.85*s, 0.85*s))
        self.sobre.append('<Path Fill="%s" Stroke="#FFFFFF" StrokeThickness="0.45" StrokeLineJoin="Round">'
                          '<Path.Data>%s</Path.Data><Path.RenderTransform><TransformGroup>'
                          '<TranslateTransform Y="%.2f"/><RotateTransform Angle="%g"/><TranslateTransform X="%.2f" Y="%.2f"/>'
                          '</TransformGroup></Path.RenderTransform></Path>' % (MARINHO, geo, -2.0*s, ang, c[0], c[1]))

    def xaml(self, nome, descricao):
        xs = [p[0] for p in self.todos]; ys = [p[1] for p in self.todos]
        m = 0.6
        x0, x1, y0, y1 = min(xs)-m, max(xs)+m, min(ys)-m, max(ys)+m
        lado = max(x1-x0, y1-y0)
        tx = -x0 + (lado-(x1-x0))/2; ty = -y0 + (lado-(y1-y0))/2
        corpo = []
        for _, bordas, fills, caps in sorted(self.objetos, key=lambda o: o[0]):
            corpo += bordas + fills + caps
        corpo += self.sobre
        return ('<!-- Icone "%s": %s. Desenho proprio do TrichesMEP Hidro, gerado por tools/gerar-icones-mep.py. -->\n'
                '<Viewbox xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" Stretch="Uniform">\n'
                '<Canvas Width="%.2f" Height="%.2f">\n<Canvas.RenderTransform><TranslateTransform X="%.2f" Y="%.2f"/>'
                '</Canvas.RenderTransform>\n%s\n</Canvas>\n</Viewbox>\n' % (nome, descricao, lado, lado, tx, ty, '\n'.join(corpo)))

X, Y, Z = (1, 0, 0), (0, 1, 0), (0, 0, 1)
NX, NY, NZ = (-1, 0, 0), (0, -1, 0), (0, 0, -1)
icones = {}

def icone(nome, descricao):
    def reg(f):
        i = Icone(); f(i); icones[nome] = (i, descricao); return f
    return reg


def xy(ang):
    a = math.radians(ang); return (-math.sin(a), math.cos(a), 0)

def yz(ang):
    a = math.radians(ang); return (0, math.cos(a), math.sin(a))

@icone('ferramentas-mep', 'cotovelo ligando dois tubos e uma chave de boca')
def _(i):
    b1, b2 = i.cotovelo((0, 0, 0), Y, X)
    i.cano((0, -5, 0), b1); i.cano(b2, (5, 0, 0))
    i.chave((-2.6, 0.4, 3.0), tam=2.4, ang=40)

@icone('conectar-elementos', 'tubo movel avancando ate a bolsa do tubo fixo')
def _(i):
    i.cano((0, -5, 0), (0, -0.6, 0)); i.luva((0, 0.5, 0), NY)
    i.cano((0, 2.6, 0), (0, 6.5, 0))
    i.seta((0, 6.0, 2.7), (0, 1.6, 2.7))

@icone('conectar-cadeia', 'tres tubos em fila, cada um avancando ate o anterior')
def _(i):
    i.cano((0, -7.2, 0), (0, -4.6, 0)); i.luva((0, -3.5, 0), NY)
    i.cano((0, -1.6, 0), (0, 1.2, 0)); i.luva((0, 2.3, 0), NY)
    i.cano((0, 4.2, 0), (0, 7.0, 0))
    i.seta((0, 1.0, 2.6), (0, -2.4, 2.6), larg=0.85)
    i.seta((0, 6.8, 2.6), (0, 3.4, 2.6), larg=0.85)

@icone('conectar-alinhar', 'tubo movel girando para o eixo do tubo fixo e avancando ate a bolsa')
def _(i):
    i.cano((0, -5, 0), (0, -0.6, 0)); i.luva((0, 0.5, 0), NY)
    a = (0, 3.0, 0)
    i.fantasma(a, (0, 7.2, 0))
    i.cano(a, add(a, mul(xy(-60), 4.2)))
    i.arco(a, (0, 1, 0), (-1, 0, 0), 5.6, math.radians(-54), math.radians(-10), larg=0.9)

@icone('conectar-alinhar-cadeia', 'tubos fora de eixo girando para entrar em fila com o fixo')
def _(i):
    i.cano((0, -7.2, 0), (0, -4.6, 0)); i.luva((0, -3.5, 0), NY)
    a1 = (0, -1.6, 0); i.cano(a1, add(a1, mul(xy(-55), 3.0)))
    a2 = (0, 3.6, 0); i.cano(a2, add(a2, mul(xy(-55), 3.0)))
    i.arco(a1, (0, 1, 0), (-1, 0, 0), 4.2, math.radians(-50), math.radians(-10), larg=0.8)
    i.arco(a2, (0, 1, 0), (-1, 0, 0), 4.2, math.radians(-50), math.radians(-10), larg=0.8)

@icone('desconectar', 'tubo saindo da bolsa do outro, com setas de afastamento')
def _(i):
    i.cano((0, -5, 0), (0, -0.6, 0)); i.luva((0, 0.5, 0), NY)
    i.cano((0, 2.4, 0), (0, 6.5, 0))
    i.seta((0, -1.4, 2.7), (0, -5.0, 2.7), cor=VERMELHO)
    i.seta((0, 2.6, 2.7), (0, 6.2, 2.7), cor=VERMELHO)

@icone('desconectar-tudo', 'te com os tres tubos se afastando')
def _(i):
    b = i.te((0, 0, 0), Y, X)
    i.cano((0, -6.5, 0), add(b[0], (0, -1.3, 0)))
    i.cano(add(b[1], (0, 1.3, 0)), (0, 6.5, 0))
    i.cano(add(b[2], (1.3, 0, 0)), (6.5, 0, 0))
    i.seta((0, -3.8, 2.8), (0, -7.0, 2.8), cor=VERMELHO, larg=0.85)
    i.seta((0, 3.8, 2.8), (0, 7.0, 2.8), cor=VERMELHO, larg=0.85)
    i.seta((3.8, 0, 2.8), (7.0, 0, 2.8), cor=VERMELHO, larg=0.85)

@icone('te', 'te azul unindo o ramal ao principal')
def _(i):
    b = i.te((0, 0, 0), Y, X)
    i.cano((0, -6, 0), b[0]); i.cano(b[1], (0, 6, 0)); i.cano(b[2], (5.5, 0, 0))

@icone('te-declividade', 'te com o ramal inclinado e o triangulo de declividade')
def _(i):
    db = norm((1, 0, 0.25))
    b = i.te((0, 0, 0), Y, db)
    i.cano((0, -6, 0), b[0]); i.cano(b[1], (0, 6, 0)); i.cano(b[2], add(b[2], mul(db, 3.4)))
    i.declive((3.4, 4.6, -1.2))

@icone('alinhar-ramal', 'ramal descendo ate a cota do principal')
def _(i):
    i.cano((0, -5.5, 0), (0, 5.5, 0))
    i.fantasma((1.2, 0, 0), (6.2, 0, 0))
    i.cano((1.2, 0, 4.6), (6.2, 0, 4.6))
    i.seta((3.9, 0, 3.4), (3.9, 0, 1.2), larg=0.85)

@icone('alinhar-ramal-declividade', 'ramal descendo ate o principal e subindo com a declividade')
def _(i):
    i.cano((0, -5.5, 0), (0, 5.5, 0))
    i.fantasma((1.2, 0, 0), (6.2, 0, 1.3))
    i.cano((1.2, 0, 4.8), (6.2, 0, 4.8))
    i.seta((3.9, 0, 3.6), (3.9, 0, 1.6), larg=0.85)
    i.declive((3.0, 4.4, -1.4))

@icone('aparar-ramal', 'principal e ramal aparados no cruzamento e ligados por cotovelo')
def _(i):
    b1, b2 = i.cotovelo((0, 0, 0), Y, X)
    i.cano((0, -5, 0), b1); i.cano(b2, (5, 0, 0))
    i.fantasma((0, 1.6, 0), (0, 5.0, 0))
    i.fantasma((-4.2, 0, 0), (-1.6, 0, 0))

@icone('aparar-ramal-declividade', 'principal e ramal aparados, cotovelo e ramal com declividade')
def _(i):
    d2 = norm((1, 0, 0.25))
    b1, b2 = i.cotovelo((0, 0, 0), Y, d2)
    i.cano((0, -5, 0), b1); i.cano(b2, add(b2, mul(d2, 3.2)))
    i.fantasma((0, 1.6, 0), (0, 5.0, 0))
    i.fantasma((-4.2, 0, 0), (-1.6, 0, 0))
    i.declive((3.6, 4.4, -1.2))

@icone('alinhar-3-d', 'tubo deslocado nos tres eixos ate a bolsa do fixo, sem ligar')
def _(i):
    i.cano((0, -5, 0), (0, -0.6, 0)); i.luva((0, 0.5, 0), NY)
    p = (-2.6, 3.4, 3.2)
    i.cano(p, add(p, (0, 3.6, 0)))
    i.tracejado([p, (-2.6, 3.4, 0), (0, 3.4, 0)])
    i.seta((0, 3.4, 0), (0, 1.0, 0), larg=0.8)
    i.texto((0, -3.4, 3.6), '3D', tam=3.0)

def girar(i, graus, duas=False, txt=None):
    b1, _ = i.cotovelo((0, 0, 0), NX, Z)
    i.cano((7.4, 0, 0), b1)
    t0 = math.radians(200); t1 = t0 - math.radians(graus)
    i.arco((5.2, 0, 0), (0, 1, 0), (0, 0, 1), 2.6, t0, t1, duas=duas)
    if txt: i.texto((1.0, -3.4, 2.4), txt, tam=2.6)

@icone('girar-livre', 'cotovelo com seta de giro nos dois sentidos em torno do eixo do tubo')
def _(i): girar(i, 280, duas=True)

@icone('girar-45', 'cotovelo com seta de giro de 45 graus em torno do eixo do tubo')
def _(i): girar(i, 70, txt='45\u00b0')

@icone('girar-90', 'cotovelo com seta de giro de 90 graus em torno do eixo do tubo')
def _(i): girar(i, 110, txt='90\u00b0')

@icone('girar-180', 'cotovelo com seta de giro de 180 graus em torno do eixo do tubo')
def _(i): girar(i, 190, txt='180\u00b0')

def cotovelo(i, d2, seta):
    b1, b2 = i.cotovelo((0, 0, 0), NX, d2)
    i.cano((6.4, 0, 0), b1)
    i.cano(b2, add(b2, mul(d2, 3.6)))
    i.seta(*seta)

@icone('cotovelo-cima', 'cotovelo novo virando o tubo para cima')
def _(i): cotovelo(i, Z, ((2.6, 0, 2.2), (2.6, 0, 6.2)))

@icone('cotovelo-baixo', 'cotovelo novo virando o tubo para baixo')
def _(i): cotovelo(i, NZ, ((2.6, 0, -2.2), (2.6, 0, -6.2)))

@icone('cotovelo-esquerda', 'cotovelo novo virando o tubo para a esquerda em planta')
def _(i): cotovelo(i, NY, ((0, -2.0, 2.6), (0, -5.8, 2.6)))

@icone('cotovelo-direita', 'cotovelo novo virando o tubo para a direita em planta')
def _(i): cotovelo(i, Y, ((0, 2.0, 2.6), (0, 5.8, 2.6)))

@icone('extensao', 'conexao com tubo novo de mesmo diametro saindo da boca livre')
def _(i):
    b1, b2 = i.cotovelo((0, 0, 0), Y, X)
    i.cano((0, -5, 0), b1); i.cano(b2, (5, 0, 0))
    i.mais((0, 1.6, 2.2), tam=1.7)

@icone('apagar-sistema', 'rede com te e um xis de remocao do sistema')
def _(i):
    b = i.te((0, 0, 0), Y, X)
    i.cano((0, -6, 0), b[0]); i.cano(b[1], (0, 6, 0)); i.cano(b[2], (5.5, 0, 0))
    i.xis((-0.6, -2.6, 3.4), tam=2.0)

os.makedirs(SAIDA, exist_ok=True)
for nome, (i, desc) in icones.items():
    with open(os.path.join(SAIDA, nome + '.xaml'), 'w', encoding='ascii', newline='\r\n') as f:
        f.write(i.xaml(nome, desc).replace('\u00b0', '&#176;'))
print(len(icones), 'desenhos')
