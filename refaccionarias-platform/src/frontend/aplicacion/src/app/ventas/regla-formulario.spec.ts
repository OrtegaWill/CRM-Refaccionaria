import { TestBed } from '@angular/core/testing';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { VEN, pulsar } from '../../pruebas/ven';
import { Reglas } from './reglas';

const CATEGORIAS = '/api/v1/cat/categorias?pagina=1&tamano=200&activo=true';

/** Instantes armados con la hora del equipo: el resultado no depende de la zona del ejecutor. */
const inicio = (dia: number) => new Date(2026, 11, dia, 0, 0, 0, 0).toISOString();
const fin = (dia: number) => new Date(2026, 11, dia, 23, 59, 59, 999).toISOString();

/** Las 23:30 del día en el equipo, escritas una hora por delante: el texto dice el día siguiente en cualquier zona. */
function conTextoDelDiaSiguiente(dia: number): string {
  const f = new Date(2026, 11, dia, 23, 30);
  const desfase = -f.getTimezoneOffset() + 60;
  const pared = new Date(f.getTime() + desfase * 60_000).toISOString().slice(0, 19);
  const dos = (n: number) => String(n).padStart(2, '0');
  const abs = Math.abs(desfase);
  return `${pared}${desfase < 0 ? '-' : '+'}${dos(Math.floor(abs / 60))}:${dos(abs % 60)}`;
}

const regla = (vigenteDesde: string, vigenteHasta: string | null) => ({
  id: 'r-1',
  tipo: 'promocion',
  nombre: 'Regla de prueba',
  porcentaje: 8,
  vigenteDesde,
  vigenteHasta,
  activa: true,
  version: 4,
});

describe('IT-280: vigencia por día de las reglas de descuento (SPEC-VEN-001 §5, DEC-218)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function abrir(boton_: string, lista: object[]) {
    const ctl = configurar([], { banderas: { venPos: true } });
    await conSesion(ctl, permisos('cat.precio.administrar'));
    const f = TestBed.createComponent(Reglas);
    f.detectChanges();
    ctl.expectOne(`${VEN}/reglas-descuento?pagina=1&tamano=50`).flush(pagina(lista));
    await asentar(f);
    boton(f.nativeElement, boton_)?.click();
    await asentar(f);
    ctl.expectOne(CATEGORIAS).flush(pagina([], 200));
    await asentar(f);
    const poner = (etiqueta: string, valor: string) =>
      escribir(campoPorEtiqueta(capa(), etiqueta), valor);
    const campo = (etiqueta: string) =>
      (campoPorEtiqueta(capa(), etiqueta) as HTMLInputElement).value;
    const guardar = async () => {
      await asentar(f);
      (capa().querySelector('[data-guardar-regla]') as HTMLButtonElement).click();
      await asentar(f);
    };
    return { f, ctl, poner, campo, guardar };
  }

  const DESDE = 'Vigente desde (AAAA-MM-DD)';
  const HASTA = 'Vigente hasta (AAAA-MM-DD, vacío: sin fin)';
  const editar = (r: object) => abrir('Editar regla Regla de prueba', [r]);

  it('alta: «desde D hasta D» manda el día completo del equipo', async () => {
    const m = await abrir('Nueva regla', []);
    m.poner('Nombre', 'Un día');
    m.poner('Porcentaje (%)', '8');
    m.poner(DESDE, '2026-12-05');
    m.poner(HASTA, '2026-12-05');
    await m.guardar();
    const cuerpo = m.ctl.expectOne(`${VEN}/reglas-descuento`).request.body;
    expect(cuerpo.vigenteDesde).toBe(inicio(5));
    expect(cuerpo.vigenteHasta).toBe(fin(5));
  });

  it('editar la vigencia manda inicio y fin del día; vaciar «hasta» manda null', async () => {
    const m = await editar(regla(inicio(1), fin(10)));
    m.poner(DESDE, '2026-12-02');
    m.poner(HASTA, '2026-12-12');
    await m.guardar();
    const q = m.ctl.expectOne(`${VEN}/reglas-descuento/r-1`);
    expect(q.request.body).toEqual({ vigenteDesde: inicio(2), vigenteHasta: fin(12), version: 4 });
    q.flush({ codigo: 'core.datos_invalidos' }, { status: 422, statusText: 'x' });
    m.poner(DESDE, '2026-12-01');
    m.poner(HASTA, '');
    await m.guardar();
    expect(m.ctl.expectOne(`${VEN}/reglas-descuento/r-1`).request.body).toEqual({
      vigenteHasta: null,
      version: 4,
    });
  });

  it('volver a guardar sin tocar las fechas no las manda: el día no se corre', async () => {
    const m = await editar(regla(inicio(1), fin(10)));
    expect(m.campo(DESDE)).toBe('2026-12-01');
    expect(m.campo(HASTA)).toBe('2026-12-10');
    m.poner('Porcentaje (%)', '9');
    await m.guardar();
    expect(m.ctl.expectOne(`${VEN}/reglas-descuento/r-1`).request.body).toEqual({
      porcentaje: 9,
      version: 4,
    });
  });

  it('una regla ya guardada a las 00:00 muestra su día y no se reenvía sola', async () => {
    const m = await editar(regla(inicio(1), inicio(10)));
    expect(m.campo(HASTA)).toBe('2026-12-10');
    m.poner('Porcentaje (%)', '9');
    await m.guardar();
    expect(m.ctl.expectOne(`${VEN}/reglas-descuento/r-1`).request.body).toEqual({
      porcentaje: 9,
      version: 4,
    });
  });

  it('carga el día del equipo, no el que dice el texto del instante', async () => {
    const m = await editar(regla(conTextoDelDiaSiguiente(1), conTextoDelDiaSiguiente(10)));
    expect(m.campo(DESDE)).toBe('2026-12-01');
    expect(m.campo(HASTA)).toBe('2026-12-10');
  });

  describe('IT-291: búsqueda de producto en la regla (Enter y respuestas viejas)', () => {
    const BUSCAR = (q: string) => `/api/v1/cat/conceptos?pagina=1&tamano=8&q=${q}&estado=activo`;
    const campoBusqueda = () => capa().querySelector('ui-busqueda input') as HTMLInputElement;
    const listaDeProductos = () => capa().querySelector('[data-productos]')?.textContent ?? '';
    const PIEZA_A = { id: 'c-1', codigo: 'AB-1', nombre: 'Pieza vieja' };
    const PIEZA_B = { id: 'c-2', codigo: 'ABC-2', nombre: 'Pieza nueva' };
    const producto = () => ({ ...regla(inicio(1), fin(10)), tipo: 'producto', conceptoId: null });

    it('IT-291: código y Enter listan la pieza (SPEC-VEN-001 §6.1)', async () => {
      const m = await editar(producto());
      escribir(campoBusqueda(), 'AB-1');
      pulsar('Enter', campoBusqueda());
      m.ctl.expectOne(BUSCAR('AB-1')).flush(pagina([PIEZA_A], 1));
      await asentar(m.f);
      expect(listaDeProductos()).toContain('Pieza vieja');
    });

    it('IT-291: una respuesta de una búsqueda anterior se ignora', async () => {
      const m = await editar(producto());
      escribir(campoBusqueda(), 'AB');
      pulsar('Enter', campoBusqueda());
      escribir(campoBusqueda(), 'ABC');
      pulsar('Enter', campoBusqueda());
      const vieja = m.ctl.expectOne(BUSCAR('AB'));
      const nueva = m.ctl.expectOne(BUSCAR('ABC'));
      nueva.flush(pagina([PIEZA_B], 1));
      await asentar(m.f);
      vieja.flush(pagina([PIEZA_A], 1));
      await asentar(m.f);
      expect(listaDeProductos()).toContain('Pieza nueva');
      expect(listaDeProductos()).not.toContain('Pieza vieja');
    });
  });
});
