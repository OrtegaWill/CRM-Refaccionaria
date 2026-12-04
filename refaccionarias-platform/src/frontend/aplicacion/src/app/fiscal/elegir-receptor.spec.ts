import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  conSesion,
  configurar,
  escribir,
  limpiar,
} from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { ElegirReceptor, ReceptorElegido } from './elegir-receptor';

// Datos inventados.
const TERCEROS = `${API}/ter/terceros`;
const tercero = (id: string, nombre: string, extra: object = {}) => ({
  id,
  nombre,
  identificadorFiscal: null,
  estado: 'activo',
  esPublicoGeneral: false,
  ...extra,
});

@Component({
  imports: [ElegirReceptor],
  template: `<app-elegir-receptor (elegido)="elegido.set($event)" />`,
})
class Anfitrion {
  readonly elegido = signal<ReceptorElegido | null>(null);
}

async function montar() {
  const ctl = configurar([], {});
  await conSesion(ctl, permisos('ter.tercero.consultar'));
  const f = TestBed.createComponent(Anfitrion);
  document.body.append(f.nativeElement);
  await asentar(f);
  const el = f.nativeElement as HTMLElement;
  const campo = () => campoPorEtiqueta(el, 'Buscar a quien pide la factura')!;
  const buscar = async (q: string) => {
    escribir(campo(), q);
    await asentar(f);
    boton(el, 'Buscar')!.click();
    await asentar(f);
  };
  return { ctl, f, el, campo, buscar, ver: () => asentar(f) };
}

describe('Elegir a quién se factura (IT-183; SPEC-FIS-001 F15)', () => {
  afterEach(() => {
    document.querySelectorAll('body > div').forEach((n) => n.remove());
    limpiar();
  });

  it('toma el foco, busca en el servidor, no ofrece el público en general y entrega el elegido', async () => {
    const m = await montar();
    expect(document.activeElement).toBe(m.campo());
    await m.buscar('ficticio');
    const p = m.ctl.expectOne((r) => r.url === TERCEROS);
    expect(p.request.params.get('q')).toBe('ficticio');
    p.flush({
      datos: [
        tercero('t-0', 'Público en general', { esPublicoGeneral: true }),
        tercero('t-2', 'Dos ficticio', { estado: 'inactivo' }),
      ],
      pagina: 1,
      tamano: 20,
      total: 2,
    });
    await m.ver();
    expect(m.el.querySelectorAll('[data-receptores] li').length).toBe(1);
    expect(m.el.textContent).toContain('(inactivo)');
    expect(await violacionesAxe(m.el)).toEqual([]);
    (m.el.querySelector('[aria-label="Facturar a Dos ficticio"]') as HTMLElement).click();
    expect(m.f.componentInstance.elegido()).toEqual({ id: 't-2', nombre: 'Dos ficticio' });
  });

  it('sin texto no pide nada; sin resultados y con error lo dice', async () => {
    const m = await montar();
    await m.buscar('   ');
    m.ctl.expectNone((r) => r.url === TERCEROS);
    await m.buscar('nada');
    m.ctl
      .expectOne((r) => r.url === TERCEROS)
      .flush({ datos: [], pagina: 1, tamano: 20, total: 0 });
    await m.ver();
    expect(m.el.querySelector('[data-sin-resultados]')).not.toBeNull();
    await m.buscar('falla');
    m.ctl.expectOne((r) => r.url === TERCEROS).flush({}, { status: 500, statusText: 'x' });
    await m.ver();
    expect(m.el.querySelector('[data-error-receptores]')).not.toBeNull();
  });

  it('una respuesta atrasada no pisa la última búsqueda (L29)', async () => {
    const m = await montar();
    await m.buscar('uno');
    const primera = m.ctl.expectOne((r) => r.url === TERCEROS);
    escribir(m.campo(), 'dos');
    await m.ver();
    m.campo().dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    await m.ver();
    m.ctl
      .expectOne((r) => r.url === TERCEROS)
      .flush({ datos: [tercero('t-2', 'Dos ficticio')], pagina: 1, tamano: 20, total: 1 });
    primera.flush({ datos: [tercero('t-1', 'Uno ficticio')], pagina: 1, tamano: 20, total: 1 });
    await m.ver();
    expect(m.el.textContent).toContain('Dos ficticio');
    expect(m.el.textContent).not.toContain('Uno ficticio');
  });
});
