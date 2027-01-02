/* A Clari em canvas: peças 3D da pasta clari/ (corpo, braços e objetos) montadas num quadro de 200 x 200,
   com o rosto, a estrela e as partículas desenhados por cima, para ela piscar, olhar e reagir.
   Só anima enquanto aparece na tela, e fica parada se a pessoa pausou as animações. */
(() => {
  const TURQUESA = '#2DD4BF', ROXO = '#8B5CF6', AMBAR = '#F59E0B', BOCA = '#2BEBF0';
  const FOLGA = 20; // espaço em volta para mãos, pulos e brilhos
  const { sin, cos, abs, PI, max, min, random, atan2 } = Math;
  const PULA = new Set(['feliz', 'comemorando']);

  // As peças foram recortadas de uma imagem de 1024 x 1024; X e Y levam um ponto dela para o quadro
  const ESCALA = 0.232, X = x => 100 + (x - 499) * ESCALA, Y = y => 176 + (y - 853) * ESCALA;
  const OMBRO_DIREITO = [X(776), Y(578)], OMBRO_ESQUERDO = [X(222), Y(578)];
  const ESTRELA = [X(698), Y(160)], OLHOS = [X(423), X(600)];

  let prontas = false;
  const PECAS = Object.fromEntries(['corpo', 'braco-alto', 'braco-baixo', 'lupa', 'vassoura', 'escudo'].map(nome => {
    const img = new Image();
    img.src = `clari/${nome}.webp`;
    return [nome, img];
  }));
  const parada = document.documentElement.classList.contains('parado');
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
      new ResizeObserver(() => this.medir()).observe(tela);
      new IntersectionObserver(([e]) => { this.visivel = e.isIntersecting; this.ligar(); }).observe(tela);
    }

    /* Para onde ela olha no humor "atenta": de -1 a 1 em cada eixo. */
    olharPara(x, y) { this.alvo = [x, y]; }

    mudar(humor) {
      if (humor === this.humor) return;
      this.humor = humor;
      this.particulas = [];
      this.proxima = this.t + 0.1;
      if (humor === 'comemorando' && !parada) this.confete(22);
      if (!this.quadro) this.desenhar();
    }

    medir() {
      const lado = this.tela.clientWidth * min(devicePixelRatio || 1, 2);
      if (!lado) return;
      this.tela.width = this.tela.height = lado;
      this.desenhar();
    }

    ligar() {
      const anda = this.visivel && !parada;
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
        nova('estrela', OLHOS[1] + sorteio(30), 74, sorteio(30), -46, 0, 1.2, corDaMarca());
      } else if (this.humor === 'varrendo') {
        this.proxima = t + 0.12;
        nova('poeira', 178 - sin(t * 4) * 8 + sorteio(24), 184, (cos(t * 4) > 0 ? 1 : -1) * (20 + random() * 40), -20 - random() * 30, 30, 0.7, '#94A3B8');
      } else if (this.humor === 'comemorando') {
        this.proxima = t + 0.35;
        this.confete(2);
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
        case 'feliz': return -abs(sin(t * 3.2)) * 7;
        case 'comemorando': return -abs(sin(t * 4.4)) * 11;
        case 'varrendo': return -abs(sin(t * 8)) * 3;
        default: return sin(t * 2.2) * 4;
      }
    }

    /* ---------- Desenho ---------- */

    desenhar() {
      const { c, t, humor } = this;
      if (!this.tela.width || !prontas) return;
      const k = this.tela.width / (200 + FOLGA * 2);
      c.setTransform(k, 0, 0, k, FOLGA * k, FOLGA * k);
      c.clearRect(-FOLGA, -FOLGA, 240, 240);
      c.lineCap = c.lineJoin = 'round';
      c.imageSmoothingQuality = 'high';

      const pulo = this.pulo, olhar = this.olhar, sombra = 1 + pulo / 50;
      this.oval(100, 188, 46 * sombra, 6 * sombra, 'rgba(0,0,0,.42)');

      c.save();
      c.translate(0, pulo);
      c.translate(100, 176);
      c.rotate((humor === 'varrendo' ? sin(t * 4) * 4 : humor === 'comemorando' ? sin(t * 4.4) * 3 : olhar * 4) * PI / 180);
      const amassa = PULA.has(humor) ? max(0, 1 + pulo / 4) * 0.045 : 0; // achata um pouco quando toca o chão
      c.scale(1 + amassa * 0.6, 1 - amassa);
      c.translate(-100, -176);
      this.braco('esquerdo');
      if (humor !== 'varrendo') this.braco('direito');
      this.peca('corpo', 215, 194);
      this.estrela();
      this.rosto(olhar);
      if (humor === 'procurando') { this.lupa(); this.braco('direito'); }
      if (humor === 'varrendo') { this.vassoura(); this.braco('direito'); }
      if (humor === 'guarda') this.escudo();
      c.restore();
      this.particulas.forEach(p => this.particula(p));
      c.globalAlpha = 1;
    }

    /* Cola uma peça no lugar dela; x e y são o canto da peça na imagem original. */
    peca(nome, x, y) {
      const img = PECAS[nome];
      this.c.drawImage(img, X(x), Y(y), img.naturalWidth * ESCALA, img.naturalHeight * ESCALA);
    }

    /* Objeto solto: gira em torno de um ponto da própria imagem. */
    objeto(nome, [x, y], angulo, escala, [px, py]) {
      const { c } = this, img = PECAS[nome];
      c.save();
      c.translate(x, y); c.rotate(angulo); c.scale(escala, escala);
      c.drawImage(img, -px, -py);
      c.restore();
    }

    /* Ângulo de cada braço, em graus; positivo abre o braço para fora. */
    pose(lado) {
      const { t, humor } = this, aceno = sin(t * 7);
      if (humor === 'comemorando') return ['alto', sin(t * 9) * 8 - 2];
      if (lado === 'esquerdo') return ['baixo', sin(t * 2.2) * 3 + (humor === 'varrendo' ? 8 : 0)];
      switch (humor) {
        case 'procurando': return ['alto', -11 + this.olhar * 4];
        case 'varrendo': return ['baixo', 4 + sin(t * 4) * 4];
        case 'guarda': return ['baixo', sin(t * 2.2) * 2];
        default: return ['alto', 3 + aceno * 9];
      }
    }

    /* As peças são o braço direito levantado e o esquerdo abaixado; os outros dois são o espelho. */
    braco(lado) {
      const { c } = this, [qual, graus] = this.pose(lado);
      const direito = lado === 'direito', alto = qual === 'alto';
      c.save();
      if (direito !== alto) { c.translate(200, 0); c.scale(-1, 1); }
      const [ox, oy] = alto ? OMBRO_DIREITO : OMBRO_ESQUERDO;
      c.translate(ox, oy); c.rotate(graus * PI / 180); c.translate(-ox, -oy);
      if (alto) this.peca('braco-alto', 776, 350); else this.peca('braco-baixo', 96, 533);
      c.restore();
    }

    /* Onde fica a mão direita, já com o giro do braço. */
    mao() {
      const [qual, graus] = this.pose('direito'), a = graus * PI / 180 * (qual === 'alto' ? 1 : -1);
      const [dx, dy] = qual === 'alto' ? [21, -32] : [14, 32];
      return [OMBRO_DIREITO[0] + dx * cos(a) - dy * sin(a), OMBRO_DIREITO[1] + dx * sin(a) + dy * cos(a)];
    }

    oval(x, y, rx, ry, cor) {
      const { c } = this;
      c.beginPath(); c.ellipse(x, y, max(0, rx), max(0, ry), 0, 0, PI * 2); c.fillStyle = cor; c.fill();
    }

    traco(cor, largura, ...pontos) {
      const { c } = this;
      c.beginPath(); c.moveTo(...pontos[0]); c.quadraticCurveTo(...pontos[1], ...pontos[2]);
      c.strokeStyle = cor; c.lineWidth = largura; c.stroke();
    }

    brilho(x, y, r, cor) {
      const { c } = this, q = r * 0.16;
      c.beginPath(); c.moveTo(x, y - r);
      c.quadraticCurveTo(x + q, y - q, x + r, y); c.quadraticCurveTo(x + q, y + q, x, y + r);
      c.quadraticCurveTo(x - q, y + q, x - r, y); c.quadraticCurveTo(x - q, y - q, x, y - r);
      c.fillStyle = cor; c.fill();
    }

    estrela() {
      const { c, t, humor } = this, [x, y] = ESTRELA;
      const pulso = PULA.has(humor) ? 1.06 + sin(t * 6) * 0.1 : 1 + sin(t * 3) * 0.07, raio = 27 * pulso;
      const luz = c.createRadialGradient(x, y, 0, x, y, raio);
      luz.addColorStop(0, 'rgba(140,255,240,.7)'); luz.addColorStop(0.45, 'rgba(45,212,191,.22)'); luz.addColorStop(1, 'rgba(45,212,191,0)');
      this.oval(x, y, raio, raio, luz);
      c.save(); c.translate(x, y); c.rotate(sin(t * 1.4) * 6 * PI / 180);
      this.brilho(0, 0, 17.5 * pulso, '#fff');
      c.restore();
    }

    rosto(olhar) {
      const { t, humor } = this, atenta = humor === 'atenta';
      const dx = olhar * 5, dy = atenta ? this.foco[1] * 4.5 : 0;
      const sorrindo = humor === 'feliz' && t % 5.4 > 3.2;
      for (const x of OLHOS) {
        if (humor === 'comemorando') {
          this.oval(x, 97, 12, 12, 'rgba(255,255,255,.1)');
          this.brilho(x, 97, 14 + sin(t * 10) * 1.5, '#fff');
        } else if (sorrindo) this.traco('#fff', 4.6, [x - 8.5, 99.5], [x, 84], [x + 8.5, 99.5]);
        else this.olho(x + dx, 97 + dy, 1);
      }
      const x = 102.5 + dx * 0.6, y = 107.5 + dy * 0.6;
      if (humor === 'comemorando') {
        const { c } = this;
        c.beginPath(); c.moveTo(x - 9, y); c.lineTo(x + 9, y); c.quadraticCurveTo(x + 8, y + 10, x, y + 10); c.quadraticCurveTo(x - 8, y + 10, x - 9, y);
        c.fillStyle = BOCA; c.fill();
      } else this.traco(BOCA, 3.4, [x - 7, y + 1], [x, y + (sorrindo ? 12 : 10)], [x + 7, y + 1]);
    }

    olho(x, y, tamanho) {
      const piscando = this.t >= this.piscada, rx = 9.2 * tamanho, ry = piscando ? 1.5 : 12.8 * tamanho;
      this.oval(x, y, rx + 1.8, ry + 1.8, 'rgba(255,255,255,.13)');
      this.oval(x, y, rx, ry, '#fff');
      if (!piscando) this.oval(x + 3.4 * tamanho, y - 6 * tamanho, 2.6 * tamanho, 3.1 * tamanho, TURQUESA);
    }

    /* O cabo sai da mão e a lente fica sobre o olho direito, que aparece maior dentro dela. */
    lupa() {
      const { c } = this, mao = this.mao(), ate = [OLHOS[1] + this.olhar * 6, 97 + cos(this.t * 3) * 1.5];
      const a = atan2(mao[1] - ate[1], mao[0] - ate[0]), x = mao[0] - cos(a) * 57, y = mao[1] - sin(a) * 57;
      c.save();
      c.beginPath(); c.arc(x, y, 21.5, 0, PI * 2); c.clip();
      this.oval(x, y, 22, 22, '#0B1420');
      this.olho(x + this.olhar * 3, y, 1.28);
      this.oval(x, y, 22, 22, 'rgba(45,212,191,.13)');
      c.restore();
      c.beginPath(); c.arc(x, y, 17, PI * 1.05, PI * 1.38); c.strokeStyle = 'rgba(255,255,255,.75)'; c.lineWidth = 2.6; c.stroke();
      this.objeto('lupa', [x, y], a - PI / 2, 0.115, [261, 260]);
    }

    vassoura() { this.objeto('vassoura', this.mao(), sin(this.t * 4) * 11 * PI / 180, 0.108, [197, 480]); }

    escudo() {
      const { c, t } = this, [x, y] = [166, 145 + sin(t * 2.2) * 1.2];
      this.objeto('escudo', [x, y], sin(t * 1.6) * 2 * PI / 180, 0.078, [363, 425]);
      const passa = (t % 3.6) / 0.9;
      if (passa < 1) {
        c.save();
        c.beginPath(); c.moveTo(x, y - 24); c.lineTo(x + 19, y - 17); c.lineTo(x + 18, y + 6); c.lineTo(x, y + 24); c.lineTo(x - 18, y + 6); c.lineTo(x - 19, y - 17); c.closePath(); c.clip();
        c.translate(x, y); c.rotate(20 * PI / 180);
        c.fillStyle = 'rgba(255,255,255,.24)'; c.fillRect(-44 + passa * 80, -40, 9, 80);
        c.restore();
      }
    }

    particula(p) {
      const { c } = this, f = p.idade / p.vida;
      c.globalAlpha = (1 - f) * (p.tipo === 'poeira' ? 0.6 : 0.95);
      if (p.tipo === 'estrela') this.brilho(p.x, p.y, 6 * p.tam * (1 - f * 0.4), p.cor);
      else { const r = p.tipo === 'poeira' ? (3 + f * 7) * p.tam : 3 * p.tam; this.oval(p.x, p.y, r, r, p.cor); }
    }
  }

  window.claris = new Map([...document.querySelectorAll('canvas.clari')].map(tela => [tela, new Clari(tela)]));
  Promise.all(Object.values(PECAS).map(img => img.decode())).then(() => {
    prontas = true;
    window.claris.forEach(clari => clari.desenhar());
  });
})();
