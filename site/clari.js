/* A Clari em canvas: o mesmo desenho de src/Clarion.App/Controls/Mascot.cs, num quadro de 200 x 200.
   Só anima enquanto aparece na tela, e fica parada se a pessoa pediu menos movimento. */
(() => {
  const TURQUESA = '#2DD4BF', ROXO = '#8B5CF6', AMBAR = '#F59E0B', VISOR = '#0B0E16', CONTORNO = 'rgba(11,14,22,.44)';
  const FOLGA = 20; // espaço em volta para mãos, pulos e brilhos
  const { sin, cos, abs, PI, max, min, random, hypot, atan2 } = Math;
  const parada = matchMedia('(prefers-reduced-motion: reduce)');
  const sorteio = alcance => (random() - 0.5) * alcance;
  const corDaMarca = () => (random() < 0.5 ? TURQUESA : ROXO);

  class Clari {
    constructor(tela) {
      this.tela = tela;
      this.c = tela.getContext('2d');
      this.t = 0.45;
      this.piscada = 2.4;
      this.particulas = [];
      this.proxima = 0.6;
      this.visivel = false;
      this.humor = tela.dataset.humor;
      this.alvo = [0, 0];
      this.foco = [0, 0];
      this.membro = this.c.createLinearGradient(52, 50, 148, 166);
      this.membro.addColorStop(0, TURQUESA);
      this.membro.addColorStop(1, ROXO);
      new ResizeObserver(() => this.medir()).observe(tela);
      new IntersectionObserver(([e]) => { this.visivel = e.isIntersecting; this.ligar(); }).observe(tela);
      parada.addEventListener('change', () => this.ligar());
    }

    /* Para onde ela olha no humor "atenta": de -1 a 1 em cada eixo. */
    olharPara(x, y) { this.alvo = [x, y]; }

    mudar(humor) {
      if (humor === this.humor) return;
      this.humor = humor;
      this.particulas = [];
      this.proxima = this.t + 0.1;
      if (humor === 'comemorando' && !parada.matches) this.confete(22);
      if (!this.quadro) this.desenhar();
    }

    medir() {
      const lado = this.tela.clientWidth * min(devicePixelRatio || 1, 2);
      if (!lado) return;
      this.tela.width = this.tela.height = lado;
      this.desenhar();
    }

    ligar() {
      const anda = this.visivel && !parada.matches;
      if (anda && !this.quadro) {
        let antes = 0;
        const passo = agora => {
          this.avancar(antes ? min(0.05, (agora - antes) / 1000) : 0);
          antes = agora;
          this.desenhar();
          this.quadro = requestAnimationFrame(passo);
        };
        this.quadro = requestAnimationFrame(passo);
      } else if (!anda && this.quadro) {
        cancelAnimationFrame(this.quadro);
        this.quadro = 0;
      }
    }

    avancar(dt) {
      this.t += dt;
      this.foco = this.foco.map((v, i) => v + (this.alvo[i] - v) * min(1, dt * 9));
      if (this.t >= this.proxima) this.soltar();
      for (const p of this.particulas) {
        p.idade += dt; p.x += p.vx * dt; p.y += p.vy * dt; p.vy += p.g * dt;
      }
      this.particulas = this.particulas.filter(p => p.idade < p.vida);
      if (this.t > this.piscada + 0.14) this.piscada = this.t + 2.2 + random() * 2.6;
    }

    soltar() {
      const t = this.t;
      const nova = (tipo, x, y, vx, vy, g, vida, cor) =>
        this.particulas.push({ tipo, x, y, vx, vy, g, vida, cor, idade: 0, tam: 0.8 + random() * 0.5 });
      if (this.humor === 'procurando') {
        this.proxima = t + 0.6 + random() * 0.9;
        const [x, y] = this.lupa();
        nova('estrela', x + sorteio(14), y - 6, sorteio(30), -46, 0, 1.2, corDaMarca());
      } else if (this.humor === 'varrendo') {
        this.proxima = t + 0.12;
        const [x, y] = this.vassoura();
        nova('poeira', x + sorteio(10), y - 4, (cos(t * 4) > 0 ? 1 : -1) * (20 + random() * 40), -20 - random() * 30, 30, 0.7, '#94A3B8');
      } else if (this.humor === 'comemorando') {
        this.proxima = t + 0.35;
        this.confete(2);
      } else if (this.humor === 'preocupada') {
        this.proxima = t + 1.6;
        nova('gota', 150, 60, 6, 10, 70, 1.1, '#7DD3FC');
      } else {
        this.proxima = t + 1;
      }
    }

    confete(quantos) {
      for (let i = 0; i < quantos; i++) {
        const a = -PI / 2 + sorteio(2.6), v = 90 + random() * 110;
        this.particulas.push({
          tipo: random() < 0.5 ? 'estrela' : 'ponto', x: 100 + sorteio(40), y: 70, vx: cos(a) * v, vy: sin(a) * v, g: 220,
          vida: 1.1 + random() * 0.5, cor: random() < 0.3 ? AMBAR : corDaMarca(), idade: 0, tam: 0.8 + random() * 0.5,
        });
      }
    }

    get olhar() {
      return this.humor === 'procurando' ? sin(this.t * 1.5) : this.humor === 'varrendo' ? sin(this.t * 4) * 0.7 : this.humor === 'atenta' ? this.foco[0] : 0;
    }

    get pulo() {
      const t = this.t;
      switch (this.humor) {
        case 'feliz': return -abs(sin(t * 3.2)) * 9;
        case 'comemorando': return -abs(sin(t * 4.4)) * 20;
        case 'varrendo': return -abs(sin(t * 8)) * 3;
        default: return sin(t * 2.2) * 4;
      }
    }

    lupa() { return [100 + this.olhar * 50, 152 + cos(this.t * 3) * 3]; }
    vassoura() { return [140 + sin(this.t * 4) * 26, 184]; }

    desenhar() {
      const { c, t, humor } = this;
      if (!this.tela.width) return;
      const k = this.tela.width / (200 + FOLGA * 2);
      c.setTransform(k, 0, 0, k, FOLGA * k, FOLGA * k);
      c.clearRect(-FOLGA, -FOLGA, 240, 240);
      c.lineCap = c.lineJoin = 'round';

      const pulo = this.pulo, olhar = this.olhar, sombra = 1 + pulo / 50;
      this.oval(100, 188, 46 * sombra, 7 * sombra, 'rgba(0,0,0,.4)');

      c.save();
      c.translate(humor === 'preocupada' ? sin(t * 34) * 0.9 : 0, pulo);
      c.translate(100, 150);
      c.rotate((humor === 'varrendo' ? sin(t * 4) * 5 : olhar * 4) * PI / 180);
      c.translate(-100, -150);
      this.bracos(true);
      this.antena();
      this.corpo();
      this.rosto(olhar);
      if (humor === 'varrendo') this.desenharVassoura();
      if (humor === 'procurando') this.desenharLupa();
      if (humor === 'guarda') this.desenharEscudo();
      this.bracos(false);
      c.restore();
      this.particulas.forEach(p => this.particula(p));
      c.globalAlpha = 1;
    }

    oval(x, y, rx, ry, cor) {
      const { c } = this;
      c.beginPath(); c.ellipse(x, y, max(0, rx), max(0, ry), 0, 0, PI * 2); c.fillStyle = cor; c.fill();
    }

    traco(cor, largura, ...pontos) {
      const { c } = this;
      c.beginPath(); c.moveTo(...pontos[0]);
      if (pontos.length === 3) c.quadraticCurveTo(...pontos[1], ...pontos[2]); else c.lineTo(...pontos[1]);
      c.strokeStyle = cor; c.lineWidth = largura; c.stroke();
    }

    brilho(x, y, r, cor) {
      const { c } = this, q = r * 0.22;
      c.beginPath(); c.moveTo(x, y - r);
      c.quadraticCurveTo(x + q, y - q, x + r, y); c.quadraticCurveTo(x + q, y + q, x, y + r);
      c.quadraticCurveTo(x - q, y + q, x - r, y); c.quadraticCurveTo(x - q, y - q, x, y - r);
      c.fillStyle = cor; c.fill();
    }

    antena() {
      const { c, t, humor } = this, animada = humor === 'feliz' || humor === 'comemorando';
      this.traco('rgba(196,201,214,.9)', 4, [100, 52], [100, 34]);
      const pulso = animada ? 1.25 + sin(t * 8) * 0.15 : 1 + sin(t * 4) * 0.12;
      const luz = c.createRadialGradient(100, 26, 0, 100, 26, 18 * pulso);
      luz.addColorStop(0, humor === 'preocupada' ? 'rgba(245,158,11,.35)' : 'rgba(45,212,191,.55)');
      luz.addColorStop(1, 'rgba(45,212,191,0)');
      this.oval(100, 26, 18 * pulso, 18 * pulso, luz);
      c.save(); c.translate(100, 26); c.rotate(sin(t * 1.4) * 12 * PI / 180);
      this.brilho(0, 0, 11 * pulso, '#fff');
      c.restore();
    }

    corpo() {
      const { c } = this;
      const cor = c.createLinearGradient(58, 50, 142, 166);
      cor.addColorStop(0, TURQUESA); cor.addColorStop(1, ROXO);
      const luz = c.createRadialGradient(76, 73, 0, 76, 73, 72);
      luz.addColorStop(0, 'rgba(255,255,255,.38)'); luz.addColorStop(1, 'rgba(255,255,255,0)');
      c.beginPath(); c.roundRect(40, 50, 120, 116, 53);
      c.fillStyle = cor; c.fill(); c.fillStyle = luz; c.fill();
    }

    /* Braços para fora ficam atrás do corpo; os que seguram algo vêm na frente. */
    bracos(atras) {
      const { t, humor } = this;
      if ((humor === 'feliz' || humor === 'atenta') && atras) {
        const aceno = sin(t * 7);
        this.braco([52, 124], [30, 150], -6);
        this.braco([146, 116], [176 + aceno * 6, 84 - abs(aceno) * 3], 10);
      } else if (humor === 'comemorando' && atras) {
        const b = sin(t * 9) * 6;
        this.braco([54, 114], [24 - b, 76], -10);
        this.braco([146, 114], [176 + b, 76], 10);
      } else if (humor === 'preocupada' && !atras) {
        const b = sin(t * 30) * 1.2;
        this.braco([50, 128], [90 + b, 152], 8);
        this.braco([150, 128], [110 + b, 152], -8);
      } else if (humor === 'varrendo' && !atras) {
        const [cima, baixo] = this.cabo();
        const em = f => [cima[0] + (baixo[0] - cima[0]) * f, cima[1] + (baixo[1] - cima[1]) * f];
        this.braco([148, 124], em(0.3), -8);
        this.braco([62, 140], em(0.62), 10);
      } else if (humor === 'procurando' || humor === 'guarda') {
        if (atras) { this.braco([52, 124], [30, 150], -6); return; }
        const [x, y] = this.lupa();
        this.braco([148, 124], humor === 'guarda' ? [162, 140] : [x + 15, y - 15], -10);
      }
    }

    braco(de, ate, dobra) {
      const dx = ate[0] - de[0], dy = ate[1] - de[1], n = max(1, hypot(dx, dy));
      const cotovelo = [(de[0] + ate[0]) / 2 - dy / n * dobra, (de[1] + ate[1]) / 2 + dx / n * dobra];
      this.traco(CONTORNO, 13, de, cotovelo, ate);
      this.traco(this.membro, 10, de, cotovelo, ate);
      this.oval(...ate, 9.5, 9.5, CONTORNO);
      this.oval(...ate, 8, 8, this.membro);
      this.oval(ate[0] - 2.5, ate[1] - 3, 3, 2.2, 'rgba(255,255,255,.4)');
    }

    rosto(olhar) {
      const { c, t, humor } = this, desvio = olhar * 7, y = 99 + (humor === 'atenta' ? this.foco[1] * 5 : 0), alegre = humor === 'feliz' || humor === 'comemorando';
      c.beginPath(); c.roundRect(56, 76, 88, 54, 26); c.fillStyle = VISOR; c.fill();
      for (const x of [52, 148]) this.oval(x, 132, 8, 5, `rgba(244,114,182,${alegre ? 0.6 : 0.4})`);

      const piscando = t >= this.piscada, altura = piscando ? 3 : humor === 'preocupada' ? 16 : 20;
      for (const x of [82, 118]) {
        if (humor === 'feliz') this.traco('#fff', 5, [x - 8, y + 3], [x, y - 9], [x + 8, y + 3]);
        else if (humor === 'comemorando') this.brilho(x, y, 11 + sin(t * 10) * 1.5, '#fff');
        else {
          c.beginPath(); c.roundRect(x - 6 + desvio, y - altura / 2, 12, altura, min(6, altura / 2)); c.fillStyle = '#fff'; c.fill();
          if (!piscando) this.oval(x + desvio + 1.5, y - 3, 2.2, 2.2, TURQUESA);
        }
      }
      if (humor === 'preocupada') {
        this.traco('#fff', 3.5, [73, 86], [89, 81]);
        this.traco('#fff', 3.5, [127, 86], [111, 81]);
      }

      const x = 100 + desvio * 0.6;
      if (humor === 'comemorando') {
        c.beginPath(); c.moveTo(x - 9, 114); c.lineTo(x + 9, 114); c.quadraticCurveTo(x, 132, x - 9, 114); c.fillStyle = TURQUESA; c.fill();
      } else if (humor === 'preocupada') {
        this.traco(TURQUESA, 3.2, [x - 9, 119], [x - 4.5, 115], [x, 119]);
        this.traco(TURQUESA, 3.2, [x, 119], [x + 4.5, 123], [x + 9, 119]);
      } else {
        this.traco(TURQUESA, 3.2, [x - 7, 117], [x, 117 + (humor === 'feliz' ? 7 : 4)], [x + 7, 117]);
      }
    }

    cabo() {
      const [x, y] = this.vassoura();
      return [[178 + sin(this.t * 4) * 6, 104], [x, y - 16]];
    }

    desenharVassoura() {
      const { c } = this, [x, y] = this.vassoura(), [cima, baixo] = this.cabo();
      this.traco('#A87B52', 5, cima, baixo);
      c.save(); c.translate(x, y - 12); c.rotate(atan2(y - cima[1], x - cima[0]) - PI / 2);
      c.beginPath(); c.moveTo(-7, -6); c.lineTo(7, -6); c.lineTo(15, 14); c.lineTo(-15, 14); c.closePath();
      c.fillStyle = AMBAR; c.fill();
      for (let i = -2; i <= 2; i++) this.traco('rgba(124,74,3,.6)', 1.4, [i * 2.4, -2], [i * 5.5, 13]);
      c.restore();
    }

    desenharLupa() {
      const { c } = this, [x, y] = this.lupa();
      this.traco('#474F66', 7, [x + 15, y - 15], [x + 9, y - 9]);
      c.beginPath(); c.arc(x, y, 15, 0, PI * 2); c.fillStyle = 'rgba(45,212,191,.32)'; c.fill();
      c.strokeStyle = '#E7EAF2'; c.lineWidth = 4.5; c.stroke();
      c.beginPath(); c.arc(x, y, 9, PI * 1.05, PI * 1.45); c.strokeStyle = 'rgba(255,255,255,.8)'; c.lineWidth = 2.5; c.stroke();
    }

    desenharEscudo() {
      const { c } = this, x = 134, y = 146;
      c.beginPath(); c.moveTo(x, y - 27);
      c.quadraticCurveTo(x + 12, y - 19, x + 24, y - 19); c.lineTo(x + 24, y - 1);
      c.quadraticCurveTo(x + 22, y + 18, x, y + 28); c.quadraticCurveTo(x - 22, y + 18, x - 24, y - 1);
      c.lineTo(x - 24, y - 19); c.quadraticCurveTo(x - 12, y - 19, x, y - 27); c.closePath();
      c.fillStyle = '#141824'; c.fill(); c.strokeStyle = this.membro; c.lineWidth = 4; c.stroke();
      const brilho = (this.t % 3.6) / 0.9;
      if (brilho < 1) {
        c.save(); c.clip(); c.translate(x, y); c.rotate(20 * PI / 180);
        c.fillStyle = 'rgba(255,255,255,.22)'; c.fillRect(-44 + brilho * 80, -40, 9, 80);
        c.restore();
      }
      this.traco(TURQUESA, 5.5, [x - 10, y], [x - 3, y + 8]);
      this.traco(TURQUESA, 5.5, [x - 3, y + 8], [x + 11, y - 8]);
    }

    particula(p) {
      const { c } = this, f = p.idade / p.vida;
      c.globalAlpha = (1 - f) * (p.tipo === 'poeira' ? 0.6 : 0.95);
      if (p.tipo === 'estrela') this.brilho(p.x, p.y, 6 * p.tam * (1 - f * 0.4), p.cor);
      else if (p.tipo === 'gota') this.oval(p.x, p.y, 3 * p.tam, 4.5 * p.tam, p.cor);
      else { const r = p.tipo === 'poeira' ? (3 + f * 7) * p.tam : 3 * p.tam; this.oval(p.x, p.y, r, r, p.cor); }
    }
  }

  window.claris = new Map([...document.querySelectorAll('canvas.clari')].map(tela => [tela, new Clari(tela)]));
})();
