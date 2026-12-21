import { TestBed } from '@angular/core/testing';
import { BUSCADOR_DE_MOSTRADOR } from '@nucleo/ventas';
import type { BuscadorDeMostrador } from '@nucleo/ventas';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, capa, conSesion, escribir, limpiar } from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import {
  PERMISOS_DE_VENTA,
  POS,
  TURNO_ABIERTO,
  configurarVen,
  pulsar,
  responderCalculos,
} from '../../pruebas/ven';
import { CarritoDeVenta } from './carrito';
import { VentaMostrador } from './venta-mostrador';

/**
 * IT-515 (DEC-262): nueva distribución de la venta de mostrador. Resultados en tabla con precio y fila marcada (cambio 3),
 * Alt+D (cambio 4), Alt+E (cambio 5), ticket con alto propio (cambio 1) y crédito resumido (cambio 7). Datos ficticios.
 */
const FICTICIOS = [
  {
    conceptoId: 'c-1',
    codigo: 'COD-001',
    nombre: 'Pieza ficticia alfa',
    precio: 123.45,
    existencia: 7,
  },
  {
    conceptoId: 'c-2',
    codigo: 'COD-002',
    nombre: 'Pieza ficticia beta',
    precio: 67.89,
    existencia: 3,
  },
  {
    conceptoId: 'c-3',
    codigo: 'COD-003',
    nombre: 'Pieza ficticia gama',
    precio: 10.01,
    existencia: 0,
  },
];

function buscadorConPrecio(): BuscadorDeMostrador & { consultas: string[] } {
  const consultas: string[] = [];
  return {
    consultas,
    async buscar(q) {
      consultas.push(q);
      const t = q.trim().toLowerCase();
      const datos = FICTICIOS.filter(
        (p) => p.codigo.toLowerCase() === t || p.nombre.toLowerCase().includes(t),
      );
      return { ok: true as const, valor: { datos, total: datos.length } };
    },
  };
}

const esperar = (ms = 0) => new Promise((r) => setTimeout(r, ms));

async function montar(p: string[] = PERMISOS_DE_VENTA) {
  const buscador = buscadorConPrecio();
  const ctl = configurarVen([{ provide: BUSCADOR_DE_MOSTRADOR, useValue: buscador }]);
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(VentaMostrador);
  f.detectChanges();
  if (p.includes('pos.cobro.registrar')) ctl.expectOne(`${POS}/turnos/actual`).flush(TURNO_ABIERTO);
  await asentar(f);
  return { f, ctl, buscador, el: f.nativeElement as HTMLElement };
}
type M = Awaited<ReturnType<typeof montar>>;

const campo = (m: M) => m.el.querySelector('ui-busqueda input') as HTMLInputElement;
const filas = (m: M) => [...m.el.querySelectorAll('[data-resultados] tbody tr')];
const codigosDelTicket = (m: M) =>
  [...m.el.querySelectorAll('[data-linea] .codigo')].map((c) => c.textContent?.trim());

/** Escribe y espera el retardo de la búsqueda: los resultados quedan pintados. */
async function buscar(m: M, texto: string): Promise<void> {
  escribir(campo(m), texto);
  await esperar(300);
  await asentar(m.f);
}

async function agregarConLector(m: M, codigo: string): Promise<void> {
  escribir(campo(m), codigo);
  pulsar('Enter', campo(m));
  await asentar(m.f);
  responderCalculos(m.ctl);
  await asentar(m.f);
}

describe('IT-515 · venta de mostrador: nueva distribución (DEC-262)', () => {
  afterEach(() => {
    limpiar();
    localStorage.clear();
    sessionStorage.clear();
  });

  it('cambio 3: los resultados van en tabla con existencia y precio que manda la búsqueda', async () => {
    const m = await buscar$(await montar(), 'ficticia');
    const encabezados = [...m.el.querySelectorAll('[data-resultados] th')].map((t) =>
      t.textContent?.trim(),
    );
    expect(encabezados.slice(0, 4)).toEqual(['Código', 'Descripción', 'Existencia', 'Precio']);
    expect(filas(m)).toHaveLength(3);
    expect(filas(m)[0].textContent).toContain('$123.45');
    expect(filas(m)[1].querySelector('[data-precio-resultado]')?.textContent).toContain('$67.89');
    expect(m.el.querySelector('tr.marcada')).toBeNull();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('cambio 3: ↑↓ marcan una fila y Enter agrega la marcada, sin pasar por la cola de lectura', async () => {
    const m = await buscar$(await montar(), 'ficticia');
    const consultasAntes = m.buscador.consultas.length;
    pulsar('ArrowDown', campo(m));
    pulsar('ArrowDown', campo(m));
    await asentar(m.f);
    expect(filas(m)[1].classList).toContain('marcada');
    expect(filas(m)[1].getAttribute('aria-current')).toBe('true');
    expect(m.el.querySelector('[data-marcada-anunciada]')?.textContent).toContain('COD-002');
    pulsar('ArrowUp', campo(m));
    pulsar('ArrowUp', campo(m));
    pulsar('ArrowDown', campo(m));
    await asentar(m.f);
    expect(filas(m)[1].classList).toContain('marcada');
    pulsar('Enter', campo(m));
    await asentar(m.f);
    responderCalculos(m.ctl);
    await asentar(m.f);
    expect(codigosDelTicket(m)).toEqual(['COD-002']);
    // No se buscó otra vez: se agregó la fila que se veía.
    expect(m.buscador.consultas.length).toBe(consultasAntes);
    expect(m.el.querySelector('[data-lecturas]')).toBeNull();
    expect(campo(m).value).toBe('');
  });

  it('cambio 3: sin marcar fila, Enter sigue mandando el texto a la cola de lectura (el lector no cambia)', async () => {
    const m = await buscar$(await montar(), 'ficticia');
    pulsar('Enter', campo(m));
    await asentar(m.f);
    await esperar(20);
    await asentar(m.f);
    // Varios resultados: la cola pide elegir y no agrega nada por su cuenta.
    expect(m.el.querySelector('[data-lectura][data-estado="varios"]')).not.toBeNull();
    expect(codigosDelTicket(m)).toEqual([]);
    // Un código exacto entra solo.
    await agregarConLector(m, 'COD-003');
    expect(codigosDelTicket(m)).toEqual(['COD-003']);
  });

  it('cambio 3: si el texto cambió después de marcar, Enter no usa la fila vieja', async () => {
    const m = await buscar$(await montar(), 'ficticia');
    pulsar('ArrowDown', campo(m));
    await asentar(m.f);
    // El lector escribe otro código antes de que lleguen sus sugerencias.
    escribir(campo(m), 'COD-002');
    pulsar('Enter', campo(m));
    await asentar(m.f);
    await esperar(20);
    responderCalculos(m.ctl);
    await asentar(m.f);
    expect(codigosDelTicket(m)).toEqual(['COD-002']);
  });

  it('cambio 4: Alt+D abre «Descuento o precio» de la última línea con el cursor en el campo', async () => {
    const m = await montar();
    await agregarConLector(m, 'COD-001');
    await agregarConLector(m, 'COD-002');
    pulsar('d', document, { altKey: true });
    await asentar(m.f);
    await esperar(20);
    const dialogo = capa().querySelector('app-dialogo-ajuste') as HTMLElement;
    expect(dialogo.textContent).toContain('Pieza ficticia beta');
    expect(document.activeElement).toBe(dialogo.querySelector('ui-campo input'));
  });

  it('cambio 4: sin permiso de ajustar, Alt+D no abre nada', async () => {
    const m = await montar(
      PERMISOS_DE_VENTA.filter((p) => p !== 'ven.descuento.manual' && p !== 'ven.precio.modificar'),
    );
    await agregarConLector(m, 'COD-001');
    pulsar('d', document, { altKey: true });
    await asentar(m.f);
    expect(document.querySelector('app-dialogo-ajuste')).toBeNull();
  });

  it('cambio 5: Alt+E abre las ventas en espera con el foco en la primera; ↑↓ recorren la lista', async () => {
    const m = await montar();
    pulsar('e', document, { altKey: true });
    await asentar(m.f);
    const venta = (id: string, etiqueta: string) => ({
      id,
      etiqueta,
      lineas: [{}],
      cliente: null,
      creadaPor: { id: 'u', nombre: 'Vendedora ficticia' },
      creadaEn: '2026-12-02T09:00:00-06:00',
    });
    m.ctl
      .expectOne((r) => r.url === `${POS}/ventas-espera`)
      .flush(pagina([venta('ve-1', 'Primera ficticia'), venta('ve-2', 'Segunda ficticia')]));
    await asentar(m.f);
    await esperar(20);
    const botones = [...capa().querySelectorAll<HTMLButtonElement>('[data-recuperar]')];
    expect(document.activeElement).toBe(botones[0]);
    pulsar('ArrowDown', botones[0]);
    expect(document.activeElement).toBe(botones[1]);
    pulsar('ArrowDown', botones[1]);
    expect(document.activeElement).toBe(botones[1]);
    pulsar('ArrowUp', botones[1]);
    expect(document.activeElement).toBe(botones[0]);
  });

  it('cambios 1 y 6: total con --text-display, renglones con desplazamiento propio y Cobrar único primario', async () => {
    const m = await montar();
    await agregarConLector(m, 'COD-001');
    const css = [...document.querySelectorAll('style')].map((e) => e.textContent).join('\n');
    const regla = (selector: string) =>
      new RegExp(`${selector}\\[[^\\]]*\\][^{]*\\{([^}]*)\\}`).exec(css)?.[1] ?? '';
    expect(regla('\\.ticket-cuerpo')).toMatch(/overflow-y:\s*auto/);
    expect(regla('\\.ticket-pie')).toMatch(/flex:\s*none/);
    expect(css).toMatch(/\.gran-total[^{]*dd[^{]*\{[^}]*font:\s*var\(--text-display\)/);
    const pie = m.el.querySelector('[data-ticket-pie]') as HTMLElement;
    expect(pie.querySelector('[data-total-venta]')).not.toBeNull();
    expect(pie.querySelector('[data-cobrar]')).not.toBeNull();
    expect(m.el.querySelector('[data-ticket-cuerpo] [data-linea]')).not.toBeNull();
    expect(m.el.querySelectorAll('[data-ticket-pie] [data-variante="primario"]')).toHaveLength(1);
    // La línea muestra el precio unitario que calculó el servidor y la etiqueta de Cantidad sigue para el lector.
    expect(m.el.querySelector('[data-precio-linea]')?.textContent).toContain('c/u');
    expect(m.el.querySelector('[data-linea] ui-campo label')?.textContent).toContain(
      'Cantidad de COD-001',
    );
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});

describe('IT-748 · doble clic en la fila de resultados agrega el producto', () => {
  afterEach(() => {
    limpiar();
    localStorage.clear();
    sessionStorage.clear();
  });

  const doble = (el: Element) =>
    el.dispatchEvent(new MouseEvent('dblclick', { bubbles: true, cancelable: true }));

  it('IT-748: el doble clic en la fila agrega una sola vez, igual que el botón «Agregar»', async () => {
    const m = await buscar$(await montar(), 'ficticia');
    doble(filas(m)[1].querySelector('td code')!);
    await asentar(m.f);
    responderCalculos(m.ctl);
    await asentar(m.f);
    expect(codigosDelTicket(m)).toEqual(['COD-002']);
    // Igual que el botón: los resultados y el campo quedan limpios.
    expect(filas(m)).toHaveLength(0);
    expect(campo(m).value).toBe('');
  });

  it('IT-748: un doble clic sobre el botón interno no agrega por la fila (el botón se atiende solo)', async () => {
    const m = await buscar$(await montar(), 'ficticia');
    doble(filas(m)[0].querySelector('button')!);
    await asentar(m.f);
    expect(codigosDelTicket(m)).toEqual([]);
    expect(filas(m)).toHaveLength(3);
  });

  it('IT-748: con el cobro sin confirmar (carrito congelado) el doble clic no agrega, como el botón deshabilitado', async () => {
    const m = await buscar$(await montar(), 'ficticia');
    (m.f.componentInstance as unknown as { carrito: CarritoDeVenta }).carrito.congelado.set(true);
    await asentar(m.f);
    expect(filas(m)[0].querySelector('button')!.disabled).toBe(true);
    doble(filas(m)[0].querySelector('td code')!);
    await asentar(m.f);
    expect(codigosDelTicket(m)).toEqual([]);
  });
});

async function buscar$(m: M, texto: string): Promise<M> {
  await buscar(m, texto);
  return m;
}
