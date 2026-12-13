import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, conSesion, limpiar } from '../../pruebas/aplicacion';
import {
  CLIENTE,
  ORDEN,
  PERMISOS_ABRIR,
  RECEPCION,
  TAL,
  UNIDAD,
  configurarTaller,
  pag,
  permisosTal,
} from './ayudas-de-prueba';
import { EntregaDeLaOrden } from './entrega';
import { GarantiasActivas } from './garantias-activas';
import { OrdenFicha } from './orden-ficha';
import { Recepcion } from './recepcion';

const G = {
  id: 'g-1',
  ordenId: 'o-9',
  folio: 'S-000009',
  unidadId: 'u-1',
  lineaId: 'l-1',
  tipo: 'manoObra',
  descripcion: 'Cambio de balatas',
  desde: '2026-12-01',
  activa: true,
};
const DATOS = [
  { ...G, id: 'g-uso', descripcion: 'Solo uso', vigenteHastaUso: 5000 },
  { ...G, id: 'g-tarde', descripcion: 'Vence tarde', vigenteHastaFecha: '2027-06-01' },
  {
    ...G,
    id: 'g-pronto',
    descripcion: 'Vence pronto',
    tipo: 'refaccion',
    vigenteHastaFecha: '2027-01-15',
    condiciones: 'Sin golpes',
  },
];
const PETICION = `${TAL}/garantias?unidadId=u-1&activas=true&pagina=1&tamano=100`;
const TODAS = 'tal.orden.consultar_todas';

async function montar(permisos = [TODAS]) {
  const ctl = configurarTaller();
  await conSesion(ctl, permisosTal(...permisos));
  const f = TestBed.createComponent(GarantiasActivas);
  f.componentRef.setInput('unidadId', 'u-1');
  f.detectChanges();
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
const renglones = (el: HTMLElement) =>
  Array.from(el.querySelectorAll('[data-garantia-activa]')).map((x) =>
    x.textContent!.replace(/\s+/g, ' ').trim(),
  );

describe('Garantías activas y comprobante (IT-569 C; SPEC-TAL-004 §6.1 puntos 8 y 10; BR-TAL-015)', () => {
  afterEach(() => limpiar());

  it('pide solo las activas de la unidad y pone primero la que vence antes; axe', async () => {
    const m = await montar();
    m.ctl.expectOne({ url: PETICION, method: 'GET' }).flush({ datos: DATOS, total: 3 });
    await asentar(m.f);
    expect(renglones(m.el)).toEqual([
      'Vence pronto · Refacción · Orden S-000009 · hasta el 15/01/2027 · Sin golpes',
      'Vence tarde · Mano de obra · Orden S-000009 · hasta el 01/06/2027',
      'Solo uso · Mano de obra · Orden S-000009 · hasta 5,000 de uso',
    ]);
    expect(m.el.querySelector('[data-hay-mas]')).toBeNull();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('vacío, y avisa si hay más de las que se piden', async () => {
    const m = await montar();
    m.ctl.expectOne(PETICION).flush({ datos: [], total: 0 });
    await asentar(m.f);
    expect(m.el.querySelector('[data-sin-garantias-activas]')).not.toBeNull();
    m.f.componentRef.setInput('recarga', 'entregada');
    await asentar(m.f);
    m.ctl.expectOne(PETICION).flush({ datos: DATOS, total: 5 });
    await asentar(m.f);
    expect(m.el.querySelector('[data-hay-mas]')!.textContent).toContain('Hay 2 más');
  });

  it('con error no dice que no hay garantías; reintenta', async () => {
    const m = await montar();
    m.ctl.expectOne(PETICION).flush({}, { status: 500, statusText: 'Error' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-garantias]')).not.toBeNull();
    expect(m.el.querySelector('[data-sin-garantias-activas]')).toBeNull();
    m.el.querySelector<HTMLButtonElement>('[data-reintentar-garantias]')!.click();
    await asentar(m.f);
    m.ctl.expectOne(PETICION).flush({ datos: DATOS, total: 3 });
    await asentar(m.f);
    expect(renglones(m.el)).toHaveLength(3);
  });

  it('la respuesta atrasada de otra unidad no se muestra', async () => {
    const m = await montar();
    const vieja = m.ctl.expectOne(PETICION);
    m.f.componentRef.setInput('unidadId', 'u-2');
    await asentar(m.f);
    m.ctl.expectOne((r) => r.params.get('unidadId') === 'u-2').flush({ datos: [], total: 0 });
    await asentar(m.f);
    vieja.flush({ datos: DATOS, total: 3 });
    await asentar(m.f);
    expect(renglones(m.el)).toEqual([]);
  });

  it('sin tal.orden.consultar_todas no se muestra ni se pide', async () => {
    const m = await montar(['tal.orden.consultar']);
    await asentar(m.f);
    m.ctl.expectNone(PETICION);
    expect(m.el.textContent!.trim()).toBe('');
  });

  it('la ficha las enseña arriba, antes de las acciones y de las pestañas', async () => {
    const ctl = configurarTaller();
    await conSesion(ctl, permisosTal('tal.orden.consultar', TODAS));
    const f = TestBed.createComponent(OrdenFicha);
    f.detectChanges();
    ctl.expectOne(`${TAL}/ordenes/o-1`).flush(ORDEN);
    await asentar(f);
    ctl.expectOne(`${TAL}/ordenes/o-1/recepcion`).flush(RECEPCION);
    ctl.expectOne(PETICION).flush({ datos: DATOS, total: 3 });
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    const seccion = el.querySelector('[data-garantias-activas]')!;
    expect(renglones(el)).toHaveLength(3);
    expect(
      seccion.compareDocumentPosition(el.querySelector('ui-pestanas')!) &
        Node.DOCUMENT_POSITION_FOLLOWING,
    ).toBeTruthy();
  });

  it('la recepción las enseña al elegir la unidad', async () => {
    const ctl = configurarTaller();
    await conSesion(ctl, permisosTal(...PERMISOS_ABRIR, TODAS));
    const f = TestBed.createComponent(Recepcion);
    f.detectChanges();
    ctl.expectOne((r) => r.url.startsWith(`${TAL}/listas-verificacion`)).flush(pag([]));
    ctl.expectOne(`${TAL}/recepciones-borrador`).flush([]);
    await asentar(f);
    const c = f.componentInstance as unknown as {
      elegirCliente(t: object): Promise<void>;
      elegirUnidad(id: string): void;
    };
    void c.elegirCliente(CLIENTE);
    ctl.expectOne((r) => r.url.includes('/unidades')).flush(pag([UNIDAD]));
    await asentar(f);
    ctl.expectNone((r) => r.url.includes('/garantias'));
    c.elegirUnidad('u-1');
    await asentar(f);
    ctl.expectOne(PETICION).flush({ datos: DATOS, total: 3 });
    await asentar(f);
    expect(renglones(f.nativeElement as HTMLElement)[0]).toContain('Vence pronto');
  });

  it('comprobante: solo con la unidad entregada; descarga el PDF y enseña la falla', async () => {
    const crear = vi.fn(() => 'blob:prueba');
    Object.assign(URL, { createObjectURL: crear, revokeObjectURL: vi.fn() });
    const ctl = configurarTaller();
    await conSesion(ctl, permisosTal('tal.orden.consultar'));
    const f = TestBed.createComponent(EntregaDeLaOrden);
    f.componentRef.setInput('orden', { ...ORDEN, estado: 'listaEntrega', acciones: [] });
    f.detectChanges();
    const el = f.nativeElement as HTMLElement;
    const boton = () => el.querySelector<HTMLButtonElement>('[data-comprobante-entrega]');
    await asentar(f);
    expect(boton()).toBeNull();
    f.componentRef.setInput('orden', { ...ORDEN, estado: 'entregada', acciones: [], version: 2 });
    await asentar(f);
    const pdf = `${TAL}/ordenes/o-1/entrega/pdf`;
    boton()!.click();
    await asentar(f);
    const p = ctl.expectOne({ url: pdf, method: 'GET' });
    expect(p.request.responseType).toBe('blob');
    expect(boton()!.disabled).toBe(true);
    p.flush(new Blob(['%PDF'], { type: 'application/pdf' }));
    await asentar(f);
    expect(crear).toHaveBeenCalledOnce();
    boton()!.click();
    await asentar(f);
    ctl.expectOne(pdf).flush(new Blob(['x']), { status: 409, statusText: 'Conflicto' });
    await asentar(f);
    expect(el.querySelector('[data-error-comprobante-entrega]')).not.toBeNull();
    // Un rechazo de regla enseña el mensaje del servidor (IT-574).
    boton()!.click();
    await asentar(f);
    ctl
      .expectOne(pdf)
      .flush(
        new Blob([
          JSON.stringify({
            codigo: 'tal.orden.estado_no_admitido',
            mensaje: 'Texto del servidor.',
          }),
        ]),
        { status: 409, statusText: 'Conflicto' },
      );
    await vi.waitFor(() => {
      f.detectChanges();
      expect(el.querySelector('[data-error-comprobante-entrega]')!.textContent).toContain(
        'Texto del servidor.',
      );
    });
    expect(crear).toHaveBeenCalledOnce();
  });
});
