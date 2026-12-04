import { Component, signal, viewChild } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { ResultadoApi } from '@nucleo/inventarios';
import type { ColumnaTabla } from '@ui/pesados';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  configurar,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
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
    tituloVacio="No hay cosas de prueba"
    [columnas]="columnas"
    [claveFila]="clave"
    [consulta]="consulta"
    [revision]="revision()"
  />`,
})
class Anfitrion {
  readonly lista = viewChild.required<ListaInv<Fila>>(ListaInv);
  readonly revision = signal(0);
  readonly pendientes: ((r: Pagina) => void)[] = [];
  readonly columnas: ColumnaTabla<Fila>[] = [{ clave: 'id', encabezado: 'Clave' }];
  clave = (f: Fila) => f.id;
  consulta = () => new Promise<Pagina>((resolver) => this.pendientes.push(resolver));
}

const bien = (...ids: string[]): Pagina => ({
  ok: true,
  valor: { datos: ids.map((id) => ({ id })), total: 120 },
});
const mal = (clase: 'servidor' | 'permiso' | 'sesion' | 'no-existe' = 'servidor'): Pagina => ({
  ok: false,
  error: { clase, mensaje: 'Falla de prueba.', recargar: false },
});

describe('ListaInv: releer sin perder el foco ni lo mostrado (IT-095)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function montar() {
    configurar();
    const f = TestBed.createComponent(Anfitrion);
    const el = f.nativeElement as HTMLElement;
    document.body.appendChild(el);
    await asentar(f);
    const a = f.componentInstance;
    const responder = async (r: Pagina) => {
      a.pendientes.shift()?.(r);
      await asentar(f);
    };
    const rejilla = () => el.querySelector('[role="grid"]') as HTMLElement | null;
    return { f, a, el, responder, rejilla, texto: () => el.textContent ?? '' };
  }

  async function cargada() {
    const m = await montar();
    await m.responder(bien('uno', 'dos'));
    m.rejilla()?.focus();
    return m;
  }

  async function releer(m: Awaited<ReturnType<typeof montar>>) {
    m.a.lista().recargar();
    await asentar(m.f);
  }

  it('la primera carga sigue igual: esqueleto, sin filas ni parada de Tab', async () => {
    const m = await montar();
    expect(m.el.querySelector('ui-esqueleto')).not.toBeNull();
    expect(m.rejilla()?.hasAttribute('tabindex')).toBe(false);
  });

  it('al releer se quedan las filas, la parada de Tab y el foco', async () => {
    const m = await cargada();
    const antes = m.rejilla();
    await releer(m);
    expect(antes?.getAttribute('aria-busy')).toBe('true');
    expect(antes?.getAttribute('tabindex')).toBe('0');
    expect(m.texto()).toContain('uno');
    expect(m.el.querySelector('ui-esqueleto')).toBeNull();
    await m.responder(bien('uno', 'tres'));
    expect(m.texto()).toContain('tres');
    expect(m.rejilla()).toBe(antes);
    expect(document.activeElement).toBe(antes);
  });

  it('si la relectura falla conserva lo mostrado con aviso; al reintentar con éxito el foco va a la tabla', async () => {
    const m = await cargada();
    const antes = m.rejilla();
    await releer(m);
    await m.responder(mal());
    expect(m.el.querySelector('[data-conservado]')?.textContent).toContain('Falla de prueba.');
    expect(m.texto()).toContain('Se muestra lo último que se cargó');
    expect(m.texto()).toContain('uno');
    expect(m.texto()).toContain('120 elementos');
    expect(m.rejilla()).toBe(antes);
    expect(document.activeElement).toBe(antes);
    expect(await violacionesAxe(m.el)).toEqual([]);
    const reintentar = boton(m.el, 'Reintentar');
    reintentar?.focus();
    reintentar?.click();
    await asentar(m.f);
    expect(document.activeElement).toBe(reintentar);
    await m.responder(mal());
    expect(document.activeElement).toBe(reintentar);
    reintentar?.click();
    await asentar(m.f);
    await m.responder(bien('cuatro'));
    expect(m.el.querySelector('[data-error]')).toBeNull();
    expect(m.texto()).toContain('cuatro');
    expect(document.activeElement).toBe(m.rejilla());
  });

  for (const clase of ['permiso', 'sesion', 'no-existe'] as const) {
    it(`con un error de ${clase} no conserva lo mostrado`, async () => {
      const m = await cargada();
      await releer(m);
      await m.responder(mal(clase));
      expect(m.el.querySelector('[data-error]')).not.toBeNull();
      expect(m.rejilla()).toBeNull();
      expect(m.texto()).not.toContain('uno');
    });
  }

  for (const cambio of ['filtros', 'página'] as const) {
    it(`cambiar de ${cambio} no deja filas de la consulta anterior, ni cargando ni al fallar`, async () => {
      const m = await cargada();
      if (cambio === 'filtros') m.a.revision.set(1);
      else boton(m.el, 'Siguiente')?.click();
      await asentar(m.f);
      expect(m.el.querySelector('ui-esqueleto')).not.toBeNull();
      expect(m.texto()).not.toContain('uno');
      await m.responder(mal());
      expect(m.rejilla()).toBeNull();
      expect(m.el.querySelector('[data-conservado]')).toBeNull();
      expect(m.el.querySelector('[data-error]')).not.toBeNull();
    });
  }

  it('una lista vacía cuya relectura falla se dice como error, no como lista vacía', async () => {
    const m = await montar();
    await m.responder(bien());
    await releer(m);
    await m.responder(mal());
    expect(m.el.querySelector('[data-error]')).not.toBeNull();
    expect(m.texto()).not.toContain('No hay cosas de prueba');
  });
});
