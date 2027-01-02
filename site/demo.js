/* A demonstração da abertura: o fluxo de limpeza do app (revisar, confirmar, limpar) com números de exemplo.
   O índice usa a mesma régua do app, em src/Clarion.Core/Health/HealthScore.cs. */
(() => {
  const $ = id => document.getElementById(id);
  const menosMovimento = matchMedia('(prefers-reduced-motion: reduce)');
  const PC = { total: 238, livre: 19.4, memoria: 71 };
  const ITENS = [
    { nome: 'Cache do Windows Update', detalhe: 'Atualizações que já foram instaladas', gb: 3.1, marcado: true },
    { nome: 'Temporários do Windows', detalhe: 'Só entram arquivos com mais de 24 horas', gb: 1.9, marcado: true },
    { nome: 'Cache do Google Chrome', detalhe: 'O navegador baixa de novo quando precisar', gb: 1.4, marcado: true },
    { nome: 'Histórico do Google Chrome', detalhe: 'Vem desmarcado: os sites que você visitou', gb: 0.1, marcado: false },
    { nome: 'Cookies do Google Chrome', detalhe: 'Vem desmarcado: sair dos sites em que você entrou', gb: 0.1, marcado: false },
  ];
  const gb = n => `${n.toLocaleString('pt-BR', { minimumFractionDigits: 1, maximumFractionDigits: 1 })} GB`;
  const rampa = (v, de, ate) => Math.min(1, Math.max(0, (v - de) / (ate - de)));
  const indice = (livre, lixo) => Math.round(100
    - rampa(1 - livre / PC.total, 0.75, 1) * 40
    - rampa(PC.memoria, 60, 100) * 25
    - Math.min(20, lixo * 3));

  const clari = window.claris.get($('clari-abertura'));
  const caixas = [];
  let liberado = 0, rodada = 0;

  for (const item of ITENS) {
    const li = document.createElement('li');
    li.innerHTML = `<label><input type="checkbox"><span><strong>${item.nome}</strong>${item.detalhe}</span><b>${item.gb < 1 ? `${item.gb * 1000} MB` : gb(item.gb)}</b></label>`;
    const caixa = li.querySelector('input');
    caixa.addEventListener('change', somar);
    caixas.push(caixa);
    $('lista').append(li);
  }

  const selecionado = () => ITENS.reduce((s, item, i) => s + (caixas[i].checked ? item.gb : 0), 0);

  function somar() {
    const total = selecionado();
    $('total').textContent = gb(total);
    $('limpar').disabled = total === 0;
  }

  function mostrar(nome, foco) {
    document.querySelectorAll('#demo .tela').forEach(t => { t.hidden = t.dataset.tela !== nome; });
    document.querySelectorAll('#demo [data-pagina]').forEach(i => i.classList.toggle('ativa', i.dataset.pagina === (nome === 'inicio' ? 'inicio' : 'limpeza')));
    foco?.focus({ preventScroll: true });
  }

  function pintar(nota) {
    $('nota').textContent = Math.round(nota);
    $('arco').setAttribute('stroke-dasharray', `${nota} 100`);
    $('arco').style.stroke = `url(#${nota >= 80 ? 'g-bom' : nota >= 60 ? 'g-alerta' : 'g-ruim'})`;
  }

  /* Chama desenhar(0..1) por alguns instantes; uma rodada nova cancela a anterior. */
  function animar(ms, desenhar) {
    const minha = ++rodada;
    return new Promise(pronto => {
      if (menosMovimento.matches) { desenhar(1); pronto(); return; }
      const inicio = performance.now();
      requestAnimationFrame(function passo(agora) {
        if (minha !== rodada) return;
        const f = Math.min(1, Math.max(0, (agora - inicio) / ms));
        desenhar(f);
        if (f < 1) requestAnimationFrame(passo); else pronto();
      });
    });
  }

  function recomecar() {
    rodada++;
    liberado = 0;
    ITENS.forEach((item, i) => { caixas[i].checked = item.marcado; });
    somar();
    clari.mudar('feliz');
    pintar(indice(PC.livre, selecionado()));
    $('saude-titulo').textContent = 'Seu PC precisa de atenção';
    $('saude-texto').textContent = `O disco C: está com só ${gb(PC.livre)} livres. Dá para liberar ${gb(selecionado())}, e você revisa a lista antes.`;
    $('revisar').textContent = 'Revisar e limpar';
  }

  function fecharConfirmacao() {
    $('confirma').hidden = true;
    $('limpar').focus({ preventScroll: true });
  }

  $('revisar').addEventListener('click', () => {
    if (liberado) { recomecar(); mostrar('inicio', $('revisar')); return; }
    clari.mudar('procurando');
    mostrar('limpeza', $('limpeza-titulo'));
  });

  $('voltar').addEventListener('click', () => {
    clari.mudar('feliz');
    mostrar('inicio', $('revisar'));
  });

  $('limpar').addEventListener('click', () => {
    const quantos = caixas.filter(c => c.checked).length;
    $('confirma-titulo').textContent = `Apagar ${gb(selecionado())}?`;
    $('confirma-texto').textContent = `${quantos === 1 ? 'Uma categoria marcada' : `${quantos} categorias marcadas`}. O que está em uso agora fica como está.`;
    $('confirma').hidden = false;
    $('cancelar').focus({ preventScroll: true });
  });

  $('cancelar').addEventListener('click', fecharConfirmacao);
  $('confirma').addEventListener('keydown', e => {
    if (e.key === 'Escape') fecharConfirmacao();
    if (e.key === 'Tab') {
      e.preventDefault();
      (document.activeElement === $('cancelar') ? $('confirmar') : $('cancelar')).focus();
    }
  });

  $('confirmar').addEventListener('click', async () => {
    const total = selecionado(), marcados = ITENS.filter((_, i) => caixas[i].checked);
    const lixo = ITENS.reduce((s, item) => s + (item.marcado ? item.gb : 0), 0);
    const sobra = ITENS.reduce((s, item, i) => s + (item.marcado && !caixas[i].checked ? item.gb : 0), 0);
    $('confirma').hidden = true;
    clari.mudar('comemorando');
    mostrar('varrendo', $('varrendo-titulo'));
    await animar(3600, f => {
      $('progresso').style.transform = `scaleX(${f})`;
      $('varrendo-texto').textContent = marcados[Math.min(marcados.length - 1, Math.floor(f * marcados.length))].nome;
    });

    liberado = total;
    const de = indice(PC.livre, lixo), ate = indice(PC.livre + total, sobra);
    $('saude-titulo').textContent = `Pronto, ${gb(total)} a mais`;
    $('saude-texto').textContent = `O disco C: agora tem ${gb(PC.livre + total)} livres. O índice passou de ${de} para ${ate}.`;
    $('revisar').textContent = 'Ver de novo';
    $('aviso').textContent = `Limpeza de exemplo concluída: ${gb(total)} liberados.`;
    clari.mudar('comemorando');
    mostrar('inicio', $('saude-titulo'));
    await animar(1400, f => pintar(de + (ate - de) * (1 - (1 - f) ** 3)));
  });

  recomecar();
  mostrar('inicio');

  const surge = new IntersectionObserver(entradas => {
    for (const e of entradas) if (e.isIntersecting) { e.target.classList.add('visto'); surge.unobserve(e.target); }
  }, { rootMargin: '0px 0px -10% 0px' });
  document.querySelectorAll('[data-surge]').forEach(el => surge.observe(el));
})();
