import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  conSesion,
  escribir,
  limpiar,
} from '../../pruebas/aplicacion';
import { TAL, configurarTaller, pag, permisosTal } from './ayudas-de-prueba';
import { Configuracion } from './configuracion';

const LISTA = {
  id: 'l-1',
  nombre: 'Ingreso general',
  momento: 'ingreso',
  tipoUnidadId: null,
  activa: true,
  version: 2,
  puntos: [
    { id: 'p-1', texto: 'Luces', tipoRespuesta: 'si_no', obligatorio: true },
    { id: 'p-2', texto: 'Llantas', tipoRespuesta: 'bien_regular_mal', obligatorio: false },
  ],
};

async function montar(
  permisos = permisosTal('tal.asignacion.administrar'),
  listas: object[] = [LISTA],
) {
  const ctl = configurarTaller();
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(Configuracion);
  f.detectChanges();
  ctl.expectOne((r) => r.url.startsWith(`${TAL}/listas-verificacion`)).flush(pag(listas));
  ctl
    .expectOne((r) => r.url.includes('/ter/tipos-unidad'))
    .flush(pag([{ id: 't-1', nombre: 'Camión', activo: true }]));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Configuración del taller (IT-389; SPEC-TAL-001 §6.1, puntos 3 y 4)', () => {
  afterEach(() => limpiar());

  it('sin «tal.asignacion.administrar» no hay configuración', async () => {
    const ctl = configurarTaller();
    await conSesion(ctl, permisosTal('tal.orden.abrir'));
    const f = TestBed.createComponent(Configuracion);
    f.detectChanges();
    await asentar(f);
    expect((f.nativeElement as HTMLElement).querySelector('[data-sin-permiso]')).not.toBeNull();
  });

  it('vacío: dice qué hacer; con listas, las enumera y pasa axe', async () => {
    const v = await montar(undefined, []);
    expect(v.el.textContent).toContain('Cree la primera');
    limpiar();
    TestBed.resetTestingModule();
    const m = await montar();
    expect(m.el.textContent).toContain('Ingreso general');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('crea una lista: cuerpo exacto con Idempotency-Key', async () => {
    const m = await montar(undefined, []);
    boton(m.el, 'Nueva lista')!.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(m.el, 'Nombre de la lista'), 'Lista ficticia');
    boton(m.el, 'Agregar punto')!.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(m.el, 'Texto del punto'), 'Espejos');
    await asentar(m.f);
    boton(m.el, 'Guardar lista')!.click();
    await asentar(m.f);
    const r = m.ctl.expectOne((x) => x.method === 'POST' && x.url === `${TAL}/listas-verificacion`);
    expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
    expect(r.request.body).toEqual({
      nombre: 'Lista ficticia',
      momento: 'ingreso',
      tipoUnidadId: null,
      activa: true,
      puntos: [{ texto: 'Espejos', tipoRespuesta: 'si_no', obligatorio: false }],
    });
    r.flush({ ...LISTA, id: 'l-2' }, { status: 201, statusText: 'x' });
    await asentar(m.f);
    m.ctl
      .expectOne((x) => x.method === 'GET' && x.url.startsWith(`${TAL}/listas-verificacion`))
      .flush(pag([LISTA]));
  });

  it('edita: quitar un punto lo deja fuera del cuerpo (el servidor lo inactiva) y manda la versión', async () => {
    const m = await montar();
    boton(m.el, 'Editar')!.click();
    await asentar(m.f);
    boton(m.el, 'Quitar punto')!.click();
    await asentar(m.f);
    boton(m.el, 'Guardar lista')!.click();
    await asentar(m.f);
    const r = m.ctl.expectOne(
      (x) => x.method === 'PUT' && x.url === `${TAL}/listas-verificacion/l-1`,
    );
    expect(
      (r.request.body as { puntos: { id: string }[]; version: number }).puntos.map((p) => p.id),
    ).toEqual(['p-2']);
    expect((r.request.body as { version: number }).version).toBe(2);
    r.flush(LISTA);
  });

  it('un punto ya quitado (inactivo en el servidor) no cuenta, no se edita ni se reenvía (IT-410)', async () => {
    const m = await montar(undefined, [
      {
        ...LISTA,
        puntos: [
          { ...LISTA.puntos[0], numero: 1, activo: true },
          {
            id: 'p-9',
            texto: 'Quitado',
            tipoRespuesta: 'si_no',
            obligatorio: true,
            numero: 2,
            activo: false,
          },
        ],
      },
    ]);
    expect(m.el.textContent).toContain('1 punto(s)');
    boton(m.el, 'Editar')!.click();
    await asentar(m.f);
    expect(m.el.textContent).not.toContain('Quitado');
    boton(m.el, 'Guardar lista')!.click();
    await asentar(m.f);
    const r = m.ctl.expectOne(
      (x) => x.method === 'PUT' && x.url === `${TAL}/listas-verificacion/l-1`,
    );
    expect((r.request.body as { puntos: { id: string }[] }).puntos.map((x) => x.id)).toEqual([
      'p-1',
    ]);
    r.flush(LISTA);
  });

  it('422 tal.lista.repetida: el mensaje queda en el campo del tipo de unidad', async () => {
    const m = await montar();
    boton(m.el, 'Editar')!.click();
    await asentar(m.f);
    boton(m.el, 'Guardar lista')!.click();
    await asentar(m.f);
    m.ctl
      .expectOne((x) => x.method === 'PUT')
      .flush({ codigo: 'tal.lista.repetida' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-repetida]')?.textContent).toContain(
      'Ya hay otra lista activa',
    );
  });

  it('campos obligatorios: lee y guarda los del tipo elegido', async () => {
    const m = await montar();
    const sel = m.el.querySelector('#tipo-campos') as HTMLSelectElement;
    sel.value = 't-1';
    sel.dispatchEvent(new Event('change'));
    await asentar(m.f);
    m.ctl
      .expectOne(`${TAL}/campos-recepcion/t-1`)
      .flush({ tipoUnidadId: 't-1', campos: [{ campo: 'lectura_uso', obligatorio: true }] });
    await asentar(m.f);
    boton(m.el, 'Guardar campos')!.click();
    await asentar(m.f);
    const r = m.ctl.expectOne((x) => x.method === 'PUT' && x.url === `${TAL}/campos-recepcion/t-1`);
    expect(
      (r.request.body as { campos: { campo: string; obligatorio: boolean }[] }).campos[0],
    ).toEqual({ campo: 'lectura_uso', obligatorio: true });
    expect(
      (r.request.body as { campos: { obligatorio: boolean }[] }).campos.filter((c) => c.obligatorio)
        .length,
    ).toBe(1);
    r.flush({ tipoUnidadId: 't-1', campos: [] });
  });
});
