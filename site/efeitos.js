/* Movimento da página: abertura, cena do disco, cartões e instalação.
   Tudo que depende da rolagem é função da posição, então vai e volta junto com a pessoa.
   Cada desenho só roda enquanto aparece. Com as animações pausadas, fica o quadro final de cada um;
   se o sistema pede menos movimento, saem só as inclinações e os deslocamentos grandes. */
(() => {
  const { sin, cos, min, max, abs, hypot, round, floor, PI, random } = Math;
  const $ = id => document.getElementById(id);
  const todos = seletor => [...document.querySelectorAll(seletor)];
  const raiz = document.documentElement;
  const parado = raiz.classList.contains('parado'), leve = raiz.classList.contains('leve');
  const comMouse = matchMedia('(hover: hover) and (pointer: fine)').matches;
  const entre = (v, a = 0, b = 1) => min(b, max(a, v));
  const fase = (p, de, ate) => entre((p - de) / (ate - de));
  const suave = f => f * f * (3 - 2 * f);
  const mistura = (a, b, f) => a + (b - a) * f;
  const gb = n => `${n.toLocaleString('pt-BR', { minimumFractionDigits: 1, maximumFractionDigits: 1 })} GB`;
  const TURQUESA = '45,212,191', ROXO = '139,92,246', AMBAR = '251,191,36';

  /* ---------- Base ---------- */

  function brilho(c, x, y, r) {
    const q = r * 0.22;
    c.beginPath(); c.moveTo(x, y - r);
    c.quadraticCurveTo(x + q, y - q, x + r, y); c.quadraticCurveTo(x + q, y + q, x, y + r);
    c.quadraticCurveTo(x - q, y + q, x - r, y); c.quadraticCurveTo(x - q, y - q, x, y - r);
    c.fill();
  }

  /* Ajusta o canvas ao tamanho na página e chama quadro(dt, c, largura, altura) enquanto ele aparece. */
  function pintura(tela, { medir = () => {}, quadro }) {
    const c = tela.getContext('2d');
    let largura = 0, altura = 0, id = 0, antes = 0;
    const desenhar = dt => { if (largura) quadro(dt, c, largura, altura); };
    const passo = agora => {
      desenhar(antes ? min(0.05, (agora - antes) / 1000) : 0);
      antes = agora;
      id = requestAnimationFrame(passo);
    };
    new ResizeObserver(() => {
      const k = min(devicePixelRatio || 1, 2);
      largura = tela.clientWidth; altura = tela.clientHeight;
      tela.width = largura * k; tela.height = altura * k;
      c.setTransform(k, 0, 0, k, 0, 0);
      medir(largura, altura);
      desenhar(0);
    }).observe(tela);
    new IntersectionObserver(([e]) => {
      cancelAnimationFrame(id);
      id = antes = 0;
      if (e.isIntersecting && !parado) id = requestAnimationFrame(passo);
    }).observe(tela);
  }

  /* Liga e desliga um ciclo de tempo conforme o elemento aparece. */
  function ciclo(el, ms, virar) {
    if (parado) return;
    let id = 0;
    new IntersectionObserver(([e]) => {
      clearInterval(id);
      if (e.isIntersecting) id = setInterval(virar, ms);
    }, { threshold: 0.4 }).observe(el);
  }

  /* ---------- Entradas ---------- */

  for (const titulo of todos('[data-palavras]')) {
    const palavras = titulo.textContent.trim().split(/\s+/);
    titulo.replaceChildren(...palavras.flatMap((palavra, i) => {
      const fora = document.createElement('span'), dentro = document.createElement('span');
      fora.className = 'palavra';
      dentro.textContent = palavra;
      dentro.style.setProperty('--i', i);
      fora.append(dentro);
      return i ? [' ', fora] : [fora];
    }));
  }

  const surge = new IntersectionObserver(entradas => {
    let ordem = 0;
    for (const e of entradas) {
      if (!e.isIntersecting) continue;
      e.target.style.setProperty('--ordem', ordem++);
      e.target.classList.add('visto');
      surge.unobserve(e.target);
    }
  }, { rootMargin: '0px 0px -8% 0px' });
  todos('[data-surge], [data-palavras]').forEach(el => surge.observe(el));

  /* ---------- Abertura: a poeira some por onde o mouse passa ---------- */

  const abertura = document.querySelector('.abertura');
  const mouse = { x: -999, y: -999 };
  {
    let graos = [], brilhos = [];
    const novo = (w, h) => ({
      x: random() * w, y: random() * h, vx: (random() - 0.5) * 14, vy: -4 - random() * 10,
      lado: 3 + random() * 7, giro: random() * PI, gira: (random() - 0.5) * 0.8, idade: 0, tom: random(),
    });
    pintura($('poeira'), {
      medir(w, h) { graos = Array.from({ length: round(entre(w * h / 15000, 24, 84)) }, () => novo(w, h)); },
      quadro(dt, c, w, h) {
        c.clearRect(0, 0, w, h);
        for (const g of graos) {
          g.idade += dt; g.x += g.vx * dt; g.y += g.vy * dt; g.giro += g.gira * dt;
          if (g.y < -12) Object.assign(g, novo(w, h), { y: h + 10 });
          const d = hypot(g.x - mouse.x, g.y - mouse.y);
          if (d < 84) {
            brilhos.push({ x: g.x, y: g.y, idade: 0, r: g.lado * 1.5, cor: g.tom < 0.5 ? TURQUESA : ROXO });
            Object.assign(g, novo(w, h), { idade: -1.5 - random() * 3 });
            continue;
          }
          if (g.idade < 0) continue;
          c.save();
          c.translate(g.x, g.y); c.rotate(g.giro);
          c.fillStyle = g.tom < 0.5 ? '#9AA3B5' : '#8C86B8';
          c.globalAlpha = (0.1 + g.tom * 0.2) * (parado ? 1 : min(1, g.idade));
          c.beginPath(); c.roundRect(-g.lado / 2, -g.lado / 2, g.lado, g.lado * 1.2, 1.5); c.fill();
          c.restore();
        }
        brilhos = brilhos.filter(b => (b.idade += dt) < 0.8);
        for (const b of brilhos) {
          const f = b.idade / 0.8;
          c.fillStyle = `rgba(${b.cor},${1 - f})`;
          brilho(c, b.x, b.y - f * 26, b.r * (0.5 + sin(f * PI) * 0.9));
        }
      },
    });
  }

  const clari = window.claris.get($('clari-abertura'));
  let descanso = 0;
  if (comMouse && !parado) {
    abertura.addEventListener('pointermove', e => {
      const area = abertura.getBoundingClientRect(), ela = $('clari-abertura').getBoundingClientRect();
      mouse.x = e.clientX - area.left; mouse.y = e.clientY - area.top;
      if (clari.humor === 'feliz') clari.mudar('atenta');
      clari.olharPara(entre((e.clientX - ela.left - ela.width / 2) / 420, -1), entre((e.clientY - ela.top - ela.height / 2) / 320, -1));
      clearTimeout(descanso);
      descanso = setTimeout(() => { if (clari.humor === 'atenta') clari.mudar('feliz'); }, 2200);
    });
    abertura.addEventListener('pointerleave', () => { mouse.x = mouse.y = -999; });
  }
  $('clari-abertura').addEventListener('click', () => {
    if (clari.humor !== 'feliz' && clari.humor !== 'atenta') return;
    clari.mudar('comemorando');
    setTimeout(() => { if (clari.humor === 'comemorando') clari.mudar('feliz'); }, 1800);
  });

  /* ---------- Cena do disco ---------- */

  const disco = $('por-dentro');
  const cena = { alvo: 0, p: parado ? 0.6 : 0, blocos: [], etapa: -1 };
  {
    const LIVRE = 19.4, LIXO = 6.4;
    const dela = window.claris.get($('clari-disco')), passos = todos('.roteiro li');
    let semente = 7;
    const sorte = () => { semente = (semente * 16807) % 2147483647; return semente / 2147483647; };
    let passo = 40, topo = 0, lado = 30;

    function montar(w, h) {
      semente = 7;
      passo = w < 480 ? 30 : 44;
      lado = passo - (w < 480 ? 5 : 7);
      topo = $('clari-disco').clientWidth * 0.87;
      const colunas = floor(w / passo), linhas = floor((h - topo) / passo), margem = (w - colunas * passo) / 2;
      const lugar = i => [margem + (i % colunas + 0.5) * passo, topo + (floor(i / colunas) + 0.5) * passo];
      let ficam = 0;
      cena.blocos = Array.from({ length: colunas * linhas }, (_, i) => {
        const s = sorte(), tipo = s < 0.27 ? 'lixo' : s < 0.6 ? 'seu' : 'outro', [x, y] = lugar(i);
        return {
          tipo, x: x + (sorte() - 0.5) * 9, y: y + (sorte() - 0.5) * 9, giro: (sorte() - 0.5) * 0.32, acaso: sorte(), tom: sorte(),
          fim: tipo === 'lixo' ? null : lugar(ficam++),
        };
      });
      cena.ficam = ficam;
    }

    function desenhar(dt, c, w, h) {
      cena.p += (cena.alvo - cena.p) * (parado ? 1 : min(1, dt * 9));
      const p = parado ? 0.6 : cena.p;
      const busca = fase(p, 0.2, 0.46), ergue = suave(fase(p, 0.5, 0.62)), some = fase(p, 0.72, 0.88), junta = fase(p, 0.82, 0.98);
      const feixe = mistura(-60, w + 60, busca);
      c.clearRect(0, 0, w, h);

      const pintar = b => {
        const visto = entre((feixe - b.x) / 70), lixo = b.tipo === 'lixo';
        let { x, y, giro } = b, escala = 1, alfa = 1;
        if (lixo) {
          const f = entre(some * 1.7 - b.x / w * 0.7);
          y -= ergue * 15 + (ergue && !parado ? sin(performance.now() / 420 + b.acaso * 6) * 3 * ergue : 0);
          escala = (1 + ergue * 0.1) * (1 - suave(f));
          if (f > 0 && f < 1) {
            for (let i = 0; i < 4; i++) {
              const a = b.acaso * 6 + i * PI / 2, r = f * (30 + b.tom * 34);
              c.fillStyle = `rgba(${i % 2 ? TURQUESA : ROXO},${1 - f})`;
              brilho(c, x + cos(a) * r, y + sin(a) * r - f * 24, 7 * (1 - f * 0.5));
            }
          }
          if (escala <= 0.01) return;
        } else {
          const f = suave(entre(junta * 1.5 - b.acaso * 0.5));
          x = mistura(x, b.fim[0], f); y = mistura(y, b.fim[1], f); giro *= 1 - f;
          alfa = 1 - ergue * 0.45 * (1 - fase(p, 0.7, 0.76));
        }
        c.save();
        c.translate(x, y); c.rotate(giro); c.scale(escala, escala);
        c.globalAlpha = alfa;
        c.beginPath(); c.roundRect(-lado / 2, -lado / 2, lado, lado, lado * 0.26);
        c.fillStyle = `rgba(190,196,214,${0.1 + b.tom * 0.12})`; c.fill();
        if (b.tipo !== 'outro' && visto) {
          c.globalAlpha = alfa * visto;
          c.fillStyle = lixo ? `rgb(${AMBAR})` : `rgba(${TURQUESA},.3)`; c.fill();
          c.strokeStyle = lixo ? '#4A3303' : `rgb(${TURQUESA})`; c.lineWidth = 2.4; c.lineCap = c.lineJoin = 'round';
          const q = lado * 0.15;
          c.beginPath();
          if (lixo) { c.moveTo(-q, -q); c.lineTo(q, q); c.moveTo(q, -q); c.lineTo(-q, q); }
          else { c.moveTo(-q * 1.3, 0); c.lineTo(-q * 0.3, q); c.lineTo(q * 1.4, -q); }
          c.stroke();
        }
        c.restore();
      };
      cena.blocos.forEach(b => { if (b.tipo !== 'lixo') pintar(b); });
      cena.blocos.forEach(b => { if (b.tipo === 'lixo') pintar(b); });

      if (busca > 0 && busca < 1) {
        const luz = c.createLinearGradient(feixe - 110, 0, feixe, 0);
        luz.addColorStop(0, `rgba(${TURQUESA},0)`); luz.addColorStop(1, `rgba(${TURQUESA},.34)`);
        c.fillStyle = luz; c.fillRect(feixe - 110, topo - 8, 110, h - topo);
        c.fillStyle = '#CFFBF3'; c.fillRect(feixe - 1, topo - 8, 2, h - topo);
      }

      // A Clari acompanha o feixe e depois a varrida
      const tela = $('clari-disco'), onde = p < 0.5 ? busca : p < 0.72 ? 1 - suave(fase(p, 0.5, 0.7)) : some;
      tela.style.transform = `translateX(${mistura(0, w - tela.clientWidth, onde)}px)`;
      const etapa = p < 0.2 ? 0 : p < 0.5 ? 1 : p < 0.72 ? 2 : 3;
      dela.mudar(p < 0.19 ? 'feliz' : p < 0.48 ? 'procurando' : p < 0.72 ? 'atenta' : p < 0.9 ? 'varrendo' : 'comemorando');
      if (etapa !== cena.etapa) {
        cena.etapa = etapa;
        passos.forEach((li, i) => li.classList.toggle('ativo', i === etapa));
      }
      const [valor, nome] = etapa === 1 || etapa === 2
        ? [LIXO * suave(busca), etapa === 1 ? 'podem sair' : 'esperando o seu sim']
        : [LIVRE + LIXO * suave(some), 'livres no disco C:'];
      if ($('medida-valor').textContent !== gb(valor)) $('medida-valor').textContent = gb(valor);
      if ($('medida-nome').textContent !== nome) $('medida-nome').textContent = nome;
    }

    pintura($('blocos'), { medir: montar, quadro: desenhar });
  }

  /* ---------- Cartões ---------- */

  if (comMouse && !parado) {
    for (const cartao of todos('.mosaico .cartao, .dupla .cartao')) {
      cartao.addEventListener('pointermove', e => {
        const r = cartao.getBoundingClientRect(), x = e.clientX - r.left, y = e.clientY - r.top;
        cartao.style.setProperty('--x', `${x}px`);
        cartao.style.setProperty('--y', `${y}px`);
        if (leve) return;
        cartao.style.setProperty('--gx', `${(0.5 - y / r.height) * 4}deg`);
        cartao.style.setProperty('--gy', `${(x / r.width - 0.5) * 4}deg`);
      });
      cartao.addEventListener('pointerleave', () => {
        cartao.style.setProperty('--gx', '0deg');
        cartao.style.setProperty('--gy', '0deg');
      });
    }
  }

  // Memória: sobe até o limite, e a limpeza automática devolve
  {
    const LIMITE = 80, PONTOS = 110;
    let valores = [], uso = 64, limpando = false, resto = 0, t = 0, brilhos = [], aviso = 0;
    const avancar = () => {
      t++;
      if (limpando) { uso -= 2.4; if (uso <= 58) limpando = false; }
      else {
        uso += 0.2 + sin(t / 7) * 0.24 + sin(t / 2.3) * 0.14;
        if (uso >= LIMITE) { limpando = true; aviso = 2.4; }
      }
      valores.push(uso);
      if (valores.length > PONTOS) valores.shift();
    };
    for (let i = 0; i < 160; i++) avancar();
    aviso = 0;
    pintura($('onda'), {
      quadro(dt, c, w, h) {
        for (resto += dt; resto > 0.045; resto -= 0.045) {
          const antes = limpando;
          avancar();
          if (limpando && !antes) brilhos.push(...Array.from({ length: 12 }, () => ({ idade: 0, x: 0, y: 0, a: random() * PI * 2, v: 40 + random() * 70 })));
        }
        aviso = max(0, aviso - dt);
        const fim = w - 34, y = v => mistura(h - 6, 30, (v - 44) / 40), x = i => (i - resto / 0.045) / (PONTOS - 1) * (fim + 10) - 4;
        c.clearRect(0, 0, w, h);
        c.strokeStyle = `rgba(${AMBAR},.7)`; c.lineWidth = 1.5; c.setLineDash([5, 7]);
        c.beginPath(); c.moveTo(0, y(LIMITE)); c.lineTo(w, y(LIMITE)); c.stroke(); c.setLineDash([]);
        c.fillStyle = `rgb(${AMBAR})`; c.font = '600 14px Inter, sans-serif'; c.fillText('Limite: 80%', 30, y(LIMITE) - 10);
        c.beginPath();
        valores.forEach((v, i) => (i ? c.lineTo(x(i), y(v)) : c.moveTo(x(i), y(v))));
        c.strokeStyle = '#A78BFA'; c.lineWidth = 3; c.lineJoin = 'round'; c.stroke();
        const ponta = [x(valores.length - 1), y(uso)];
        c.lineTo(ponta[0], h); c.lineTo(0, h); c.closePath();
        const area = c.createLinearGradient(0, 20, 0, h);
        area.addColorStop(0, `rgba(${ROXO},.5)`); area.addColorStop(1, `rgba(${ROXO},0)`);
        c.fillStyle = area; c.fill();
        c.fillStyle = aviso ? `rgb(${TURQUESA})` : '#C4B5FD';
        c.beginPath(); c.arc(...ponta, 6, 0, PI * 2); c.fill();
        brilhos = brilhos.filter(b => (b.idade += dt) < 0.9);
        for (const b of brilhos) {
          const f = b.idade / 0.9;
          c.fillStyle = `rgba(${TURQUESA},${1 - f})`;
          brilho(c, ponta[0] - 8 + cos(b.a) * b.v * f, y(LIMITE) + sin(b.a) * b.v * f, 7 * (1 - f * 0.5));
        }
        const texto = `${round(uso)}%`, nome = aviso ? 'devolvendo ao Windows' : 'em uso';
        if ($('onda-valor').textContent !== texto) $('onda-valor').textContent = texto;
        if ($('onda-nome').textContent !== nome) {
          $('onda-nome').textContent = nome;
          $('onda-nome').parentElement.classList.toggle('limpando', aviso > 0);
        }
      },
    });
  }

  // Proteção: a Clari pergunta sobre um programa de cada vez
  {
    const duvidas = [
      ['fatura.pdf.exe', 'Finge ser um documento. Você conhece este programa?'],
      ['atualizador.exe', 'Abre com o Windows e não tem assinatura. Foi você que instalou?'],
      ['editor.exe', 'Foi alterado depois de assinado. Quer conferir?'],
    ];
    let qual = 0;
    ciclo($('duvida'), 4200, () => {
      const [nome, pergunta] = duvidas[++qual % duvidas.length], forte = document.createElement('strong');
      forte.textContent = nome;
      $('duvida').replaceChildren(forte, pergunta);
      $('duvida').animate([{ transform: 'scale(.9)', opacity: 0 }, { transform: 'none', opacity: 1 }], { duration: 420, easing: 'cubic-bezier(.2,1.5,.4,1)' });
    });
  }

  // Conexão: o trecho lento fica rápido depois do ajuste
  ciclo($('caminho'), 3600, () => {
    const bom = $('caminho').classList.toggle('bom'), rotulo = $('caminho').querySelector('.lento b');
    $('ajuste').textContent = bom ? 'Wi-Fi de 5 GHz ligado' : 'O atraso está no Wi-Fi';
    $('ajuste').classList.toggle('bom', bom);
    const de = bom ? 38 : 4, ate = bom ? 4 : 38, inicio = performance.now();
    requestAnimationFrame(function contar(agora) {
      const f = entre((agora - inicio) / 700);
      rotulo.textContent = `${round(mistura(de, ate, suave(f)))} ms`;
      if (f < 1) requestAnimationFrame(contar);
    });
  });

  /* ---------- Rolagem ---------- */

  const janela = document.querySelector('[data-janela]'), abre = document.querySelector('[data-abre]');
  const instalar = $('instalar'), etapas = todos('.passos li'), fim = window.claris.get($('clari-fim'));
  let marcado = false;
  function rolar() {
    marcado = false;
    const alto = innerHeight, y = scrollY;
    document.documentElement.style.setProperty('--lido', entre(y / max(1, document.documentElement.scrollHeight - alto)));
    const d = disco.getBoundingClientRect();
    cena.alvo = entre(-d.top / max(1, d.height - alto));
    if (!parado && !leve) {
      janela.style.setProperty('--deita', 1 - suave(entre(y / (alto * 0.34))));
      abre.style.setProperty('--fecha', 1 - suave(entre((alto - abre.getBoundingClientRect().top) / (alto * 0.7))));
    }
    const linha = alto * 0.68;
    let feitas = 0;
    for (const li of etapas) {
      const feita = parado || li.getBoundingClientRect().top < linha;
      li.classList.toggle('feita', feita);
      feitas += feita;
    }
    $('roda-arco').style.strokeDashoffset = 1 - feitas / etapas.length;
    fim.mudar(feitas === etapas.length ? 'comemorando' : 'feliz');
  }
  const pedir = () => { if (!marcado) { marcado = true; requestAnimationFrame(rolar); } };
  addEventListener('scroll', pedir, { passive: true });
  addEventListener('resize', pedir);
  rolar();

  /* ---------- Pausar e ligar ---------- */

  {
    const botao = $('movimento'), rotulo = parado ? 'Ligar animações' : 'Pausar animações';
    botao.title = rotulo;
    botao.setAttribute('aria-label', rotulo);
    botao.querySelector('use').setAttribute('href', parado ? '#i-tocar' : '#i-pausa');
    botao.addEventListener('click', () => {
      try { localStorage.setItem('movimento', parado ? 'ligado' : 'parado'); } catch { botao.hidden = true; return; }
      location.reload();
    });
  }

  /* ---------- Baixar ---------- */

  let some = 0;
  todos('a[href$=".exe"]').forEach(link => link.addEventListener('click', () => {
    $('recado').textContent = 'Baixando o instalador. Quando terminar, abra o arquivo.';
    $('recado').classList.add('visto');
    clari.mudar('comemorando');
    clearTimeout(some);
    some = setTimeout(() => { $('recado').classList.remove('visto'); clari.mudar('feliz'); }, 6000);
  }));
})();
