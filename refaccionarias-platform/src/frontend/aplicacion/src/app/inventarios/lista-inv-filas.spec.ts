import { Component, signal, viewChild } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { ResultadoApi } from '@nucleo/inventarios';
import type { ColumnaTabla } from '@ui/pesados';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, configurar, limpiar, simularMedidasDeTabla } from '../../pruebas/aplicacion';
import { FilasServicio } from '@ui/pesados';
import { ListaInv } from './lista-inv';

interface Fila {
  id: string;
}
type Pagina = ResultadoApi<{ datos: readonly Fila[]; total: number }>;

@Component({
  imports: [ListaInv],
  template: `<app-lista-inv
    titulo="Cosas de prueba"
    etiquetaTabla="Cosas"
    elementos="documentos"
    [columnas]="columnas"
    [claveFila]="clave"
    [consulta]="consulta"
    [revision]="revision()"
  >
    <div filtros class="herramientas"><input aria-label="Buscar" /></div>
  </app-lista-inv>`,
})
class Anfitrion {
  readonly lista = viewChild.required<ListaInv<Fila>>(ListaInv);
  readonly revision = signal(0);
  readonly pedidas: { pagina: number; tamano: number }[] = [];
  readonly columnas: ColumnaTabla<Fila>[] = [{ clave: 'id', encabezado: 'Clave' }];
  clave = (f: Fila) => f.id;
  consulta = (p: { pagina: number; tamano: number }): Promise<Pagina> => {
    this.pedidas.push(p);
    return Promise.resolve({
      ok: true,
      valor: { datos: [{ id: 'uno' }, { id: 'dos' }], total: 848 },
    });
  };
}

/** IT-481, DEC-255: el interruptor «Ver 50 filas» y el tamaño de página que caben sin desplazar. */
describe('ListaInv: «Ver 50 filas» (IT-481; DEC-255)', () => {
  let restaurar: () => void;
  beforeEach(() => {
    restaurar = simularMedidasDeTabla();
  });
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function montar() {
    configurar();
    // Diseño 2026-12: el interruptor viene encendido; estas pruebas parten de apagado para probar el ajuste (DEC-255).
    TestBed.inject(FilasServicio).ver50.set(false);
    const f = TestBed.createComponent(Anfitrion);
    const el = f.nativeElement as HTMLElement;
    document.body.appendChild(el);
    await asentar(f);
    const lista = TestBed.inject(FilasServicio);
    return { f, a: f.componentInstance, el, lista };
  }
  const interruptor = (el: HTMLElement) => el.querySelector('[data-ver-50]') as HTMLInputElement;
  /** Alto del contenedor de la tabla en el que caben `n` filas de 36 px (encabezado y bordes: 38 px). */
  const altoParaFilas = (n: number, sobrante = 0) => 38 + n * 36 + sobrante;

  it('el interruptor va en la fila de controles, a la derecha de los filtros, con el texto «Ver 50 filas»', async () => {
    const { el } = await montar();
    const fila = el.querySelector('.fila-controles') as HTMLElement;
    expect(fila.querySelector('.herramientas')).not.toBeNull();
    const etiqueta = fila.querySelector('.interruptor-filas') as HTMLElement;
    expect(etiqueta.textContent?.trim()).toBe('Ver 50 filas');
    expect(interruptor(el).getAttribute('role')).toBe('switch');
    expect(fila.querySelector('ui-interruptor-filas')!.previousElementSibling?.classList).toContain(
      'herramientas',
    );
    expect(interruptor(el).checked).toBe(false);
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('sin medida (sin ResizeObserver) la primera lectura es de 50 filas, página 1', async () => {
    const { a } = await montar();
    expect(a.pedidas).toEqual([{ pagina: 1, tamano: 50 }]);
  });

  it('apagado: con 13 filas de espacio pide 13 filas, vuelve a la página 1 y el pie se recalcula', async () => {
    const { f, a, el, lista } = await montar();
    a.pedidas.length = 0;
    lista.ajustarA(altoParaFilas(13, 20));
    await asentar(f);
    expect(a.pedidas).toEqual([{ pagina: 1, tamano: 13 }]);
    expect(el.querySelector('[data-resumen]')?.textContent).toContain(
      'Página 1 de 66 · 848 documentos',
    );
  });

  it('al redimensionar a otro alto vuelve a pedir con el nuevo tamaño; con el mismo no repite', async () => {
    const { f, a, lista } = await montar();
    lista.ajustarA(altoParaFilas(13, 5));
    await asentar(f);
    a.pedidas.length = 0;
    lista.ajustarA(altoParaFilas(13, 30));
    await asentar(f);
    expect(a.pedidas).toEqual([]);
    lista.ajustarA(altoParaFilas(18));
    await asentar(f);
    expect(a.pedidas).toEqual([{ pagina: 1, tamano: 18 }]);
  });

  it('un contenedor sin alto (0) no cambia nada', async () => {
    const { f, a, lista } = await montar();
    a.pedidas.length = 0;
    lista.ajustarA(0);
    await asentar(f);
    expect(a.pedidas).toEqual([]);
  });

  it('encendido: pide 50 filas y las medidas del contenedor dejan de importar', async () => {
    const { f, a, el, lista } = await montar();
    lista.ajustarA(altoParaFilas(13));
    await asentar(f);
    a.pedidas.length = 0;
    interruptor(el).click();
    await asentar(f);
    expect(a.pedidas).toEqual([{ pagina: 1, tamano: 50 }]);
    expect(interruptor(el).checked).toBe(true);
    // Diseño 2026-12: encendido, la tarjeta sigue llenando el alto libre y la tabla se desplaza sola con el encabezado
    // fijo (regla de Will: scroll propio y encabezado de columnas fijo).
    expect(el.querySelector('.contenedor-tabla')!.classList).toContain('ajustada');
    expect(el.querySelector('ui-tabla')!.classList).not.toContain('ajustar');
    expect(el.querySelector('ui-tabla')!.classList).toContain('desplazar');
    expect(el.querySelector('[data-resumen]')?.textContent).toContain(
      'Página 1 de 17 · 848 documentos',
    );
  });

  it('apagado: la tarjeta llena el alto libre (clases ajustada y ajustar)', async () => {
    const { el } = await montar();
    expect(el.querySelector('.contenedor-tabla')!.classList).toContain('ajustada');
    expect(el.querySelector('ui-tabla')!.classList).toContain('ajustar');
  });
});
