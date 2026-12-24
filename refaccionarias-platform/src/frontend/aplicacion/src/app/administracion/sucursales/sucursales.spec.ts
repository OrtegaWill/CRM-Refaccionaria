import { FilasServicio } from '@ui/pesados';
import { TestBed } from '@angular/core/testing';
import { Sucursal } from '@nucleo/administracion';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  PERMISOS_DE_ADMINISTRACION,
  asentar,
  boton,
  campoPorEtiqueta,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../../pruebas/aplicacion';
import { Sucursales } from './sucursales';

const LISTA = `${API}/core/sucursales`;
const CEN: Sucursal = {
  id: 's-1',
  empresaId: 'e-1',
  codigo: 'CEN',
  nombre: 'Centro',
  estado: 'activa',
  version: 2,
};
const ZONA_A = 'Zona/Prueba_A';
const ZONA_B = 'Zona/Prueba_B';
const NOR: Sucursal = {
  id: 's-2',
  empresaId: 'e-1',
  codigo: 'NOR',
  nombre: 'Norte',
  estado: 'suspendida',
  version: 4,
};
const BAJ: Sucursal = {
  id: 's-3',
  empresaId: 'e-1',
  codigo: 'VIE',
  nombre: 'Vieja',
  estado: 'baja',
  version: 7,
};
const EMPRESA = {
  id: 'e-1',
  organizacionId: 'o-1',
  razonSocial: 'Empresa de Prueba SA',
  identificadorFiscal: 'XAXX010101000',
  moneda: 'MXN',
  zonaHoraria: 'America/Mexico_City',
  preciosConImpuesto: true,
  activo: true,
  version: 6,
};

async function montar(permisos = PERMISOS_DE_ADMINISTRACION) {
  const ctl = configurar();
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(Sucursales);
  f.detectChanges();
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
async function conLista() {
  const m = await montar();
  m.ctl
    .expectOne(`${LISTA}?pagina=1&tamano=50`)
    .flush({ datos: [CEN, NOR, BAJ], pagina: 1, tamano: 50, total: 3 });
  await asentar(m.f);
  return m;
}
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const dialogo = () => document.querySelector('.ui-dialogo') as HTMLElement;
const accion = (n: string) => panel().querySelector(`[data-accion="${n}"]`) as HTMLElement;
const confirmarCon = (texto: string) =>
  Array.from(dialogo().querySelectorAll('button'))
    .find((b) => b.textContent?.trim() === texto)
    ?.click();

describe('Sucursales y empresa (IT-016, alcance 4; SPEC-CORE-001 §11)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista las sucursales con su estado y ?pagina=1&tamano=50', async () => {
    const { el } = await conLista();
    expect(el.textContent).toContain('Suspendida');
    expect(el.textContent).toContain('De baja');
    expect(el.querySelector('[data-resumen]')?.textContent).toContain('3 sucursales');
  });

  it('D9: la paginación ofrece Primero, Anterior, Siguiente y Último, como el resto de las listas', async () => {
    const { el } = await conLista();
    for (const b of ['data-primero', 'data-anterior', 'data-siguiente', 'data-ultimo'])
      expect(el.querySelector(`[${b}]`), b).not.toBeNull();
  });

  it('sin core.sucursal.administrar no pide nada', async () => {
    const { f, ctl, el } = await montar([{ permiso: 'core.rol.administrar', limite: null }]);
    await asentar(f);
    ctl.expectNone((r) => r.url.startsWith(LISTA));
    expect(el.textContent).toContain('No tienes permiso');
  });

  it('alta: POST con código y nombre', async () => {
    const m = await conLista();
    boton(m.el, 'Nueva sucursal')?.click();
    await asentar(m.f);
    boton(panel(), 'Crear sucursal')?.click();
    await asentar(m.f);
    m.ctl.expectNone((r) => r.method === 'POST');
    expect(panel().textContent).toContain('Escribe el código de la sucursal.');
    escribir(campoPorEtiqueta(panel(), 'Código'), 'SUR');
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Sur');
    await asentar(m.f);
    boton(panel(), 'Crear sucursal')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(LISTA);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({ codigo: 'SUR', nombre: 'Sur' });
    q.flush({ ...CEN, id: 's-9' }, { status: 201, statusText: 'Created' });
    await asentar(m.f);
    m.ctl
      .expectOne(`${LISTA}?pagina=1&tamano=50`)
      .flush({ datos: [CEN], pagina: 1, tamano: 50, total: 1 });
  });

  it('edición: el código no se edita; PUT con nombre, zonaHoraria (nula: hereda) y version', async () => {
    const m = await conLista();
    boton(m.el, 'Abrir la sucursal CEN')?.click();
    await asentar(m.f);
    expect(campoPorEtiqueta(panel(), 'Código')?.disabled).toBe(true);
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Centro 2');
    await asentar(m.f);
    boton(panel(), 'Guardar cambios')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${LISTA}/s-1`);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({ nombre: 'Centro 2', zonaHoraria: null, version: 2 });
  });

  it('criterio 5: 409 de versión ofrece recargar (lee la lista, no reenvía) y la siguiente edición usa la versión nueva', async () => {
    const m = await conLista();
    boton(m.el, 'Abrir la sucursal CEN')?.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Mío');
    await asentar(m.f);
    boton(panel(), 'Guardar cambios')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${LISTA}/s-1`)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    m.ctl.expectNone(`${LISTA}/s-1`);
    boton(panel(), 'Recargar')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${LISTA}?pagina=1&tamano=200`).flush({
      datos: [{ ...CEN, nombre: 'Del otro', version: 8 }],
      pagina: 1,
      tamano: 200,
      total: 1,
    });
    await asentar(m.f);
    expect(campoPorEtiqueta(panel(), 'Nombre')?.value).toBe('Del otro');
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Acordado');
    await asentar(m.f);
    boton(panel(), 'Guardar cambios')?.click();
    await asentar(m.f);
    expect(m.ctl.expectOne(`${LISTA}/s-1`).request.body).toEqual({
      nombre: 'Acordado',
      zonaHoraria: null,
      version: 8,
    });
  });

  describe('suspender, reactivar y baja (criterio 4)', () => {
    it('suspender: cancelar no llama al servidor; confirmar manda POST /suspender', async () => {
      const m = await conLista();
      boton(m.el, 'Abrir la sucursal CEN')?.click();
      await asentar(m.f);
      accion('suspender').click();
      await asentar(m.f);
      boton(dialogo(), 'Cancelar')?.click();
      await asentar(m.f);
      m.ctl.expectNone((r) => r.method === 'POST');
      accion('suspender').click();
      await asentar(m.f);
      confirmarCon('Suspender');
      await asentar(m.f);
      const q = m.ctl.expectOne(`${LISTA}/s-1/suspender`);
      expect(q.request.method).toBe('POST');
      q.flush({ ...CEN, estado: 'suspendida', version: 3 });
      await asentar(m.f);
      expect(accion('reactivar')).not.toBeNull();
    });

    it('reactivar una suspendida: confirma y manda POST /reactivar', async () => {
      const m = await conLista();
      boton(m.el, 'Abrir la sucursal NOR')?.click();
      await asentar(m.f);
      accion('reactivar').click();
      await asentar(m.f);
      confirmarCon('Reactivar');
      await asentar(m.f);
      m.ctl.expectOne(`${LISTA}/s-2/reactivar`).flush({ ...NOR, estado: 'activa', version: 5 });
    });

    it('baja: confirmación reforzada (hay que escribir el código); cancelar o un código mal escrito no llaman al servidor', async () => {
      const m = await conLista();
      boton(m.el, 'Abrir la sucursal CEN')?.click();
      await asentar(m.f);
      accion('baja').click();
      await asentar(m.f);
      expect(dialogo().textContent).toContain('es definitiva');
      const dar = () =>
        Array.from(dialogo().querySelectorAll('button')).find(
          (b) => b.textContent?.trim() === 'Dar de baja',
        ) as HTMLButtonElement;
      expect(dar().disabled).toBe(true);
      escribir(campoPorEtiqueta(dialogo(), 'Escribe «CEN»'), 'cen ');
      await asentar(m.f);
      expect(dar().disabled).toBe(true);
      boton(dialogo(), 'Cancelar')?.click();
      await asentar(m.f);
      m.ctl.expectNone((r) => r.method === 'POST');

      accion('baja').click();
      await asentar(m.f);
      escribir(campoPorEtiqueta(dialogo(), 'Escribe «CEN»'), 'CEN');
      await asentar(m.f);
      expect(dar().disabled).toBe(false);
      dar().click();
      await asentar(m.f);
      const q = m.ctl.expectOne(`${LISTA}/s-1/baja`);
      expect(q.request.method).toBe('POST');
      q.flush({ ...CEN, estado: 'baja', version: 3 });
      await asentar(m.f);
      // De baja es de solo consulta: ya no hay acciones ni edición.
      expect(panel().querySelector('[data-solo-lectura]')).not.toBeNull();
      expect(accion('baja')).toBeNull();
      expect(boton(panel(), 'Guardar cambios')).toBeNull();
    });

    it('una sucursal de baja se abre solo para consulta', async () => {
      const m = await conLista();
      boton(m.el, 'Abrir la sucursal VIE')?.click();
      await asentar(m.f);
      expect(panel().querySelector('[data-solo-lectura]')).not.toBeNull();
      expect(accion('baja')).toBeNull();
    });

    it('422 es_la_de_la_sesion se explica sin detalles internos', async () => {
      const m = await conLista();
      boton(m.el, 'Abrir la sucursal CEN')?.click();
      await asentar(m.f);
      accion('suspender').click();
      await asentar(m.f);
      confirmarCon('Suspender');
      await asentar(m.f);
      m.ctl
        .expectOne(`${LISTA}/s-1/suspender`)
        .flush(
          { codigo: 'core.sucursal.es_la_de_la_sesion', mensaje: 'interno' },
          { status: 422, statusText: 'x' },
        );
      await asentar(m.f);
      expect(panel().querySelector('[data-error]')?.textContent).toContain(
        'en la que estás trabajando',
      );
      expect(panel().textContent).not.toContain('interno');
    });
  });

  describe('zona horaria (IT-480, contrato de IT-476; AC-SYN-T6-03, 04, 05)', () => {
    let motor: unknown;
    beforeEach(() => {
      motor = (Intl as unknown as Record<string, unknown>)['supportedValuesOf'];
      (Intl as unknown as Record<string, unknown>)['supportedValuesOf'] = () => [ZONA_B, ZONA_A];
    });
    afterEach(() => {
      (Intl as unknown as Record<string, unknown>)['supportedValuesOf'] = motor;
    });
    const CON_ZONA: Sucursal = { ...CEN, zonaHoraria: null, zonaEfectiva: 'Zona/Empresa' };
    const abrirConZona = async (s: Sucursal) => {
      const m = await montar();
      m.ctl
        .expectOne(`${LISTA}?pagina=1&tamano=50`)
        .flush({ datos: [s], pagina: 1, tamano: 50, total: 1 });
      await asentar(m.f);
      boton(m.el, `Abrir la sucursal ${s.codigo}`)?.click();
      await asentar(m.f);
      return m;
    };
    const valorZona = () =>
      (panel().querySelector('ui-selector [role="combobox"]') as HTMLInputElement).value;
    const elegir = async (m: Awaited<ReturnType<typeof montar>>, texto: string) => {
      (panel().querySelector('ui-selector [role="combobox"]') as HTMLElement).click();
      await asentar(m.f);
      Array.from(document.querySelectorAll<HTMLElement>('[role="option"]'))
        .find((o) => o.textContent?.trim() === texto)
        ?.click();
      await asentar(m.f);
    };

    it('la lista muestra la zona efectiva y «(hereda)» cuando no es propia', async () => {
      const m = await montar();
      m.ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush({
        datos: [CON_ZONA, { ...NOR, zonaHoraria: ZONA_A, zonaEfectiva: ZONA_A }],
        pagina: 1,
        tamano: 50,
        total: 2,
      });
      await asentar(m.f);
      expect(m.el.textContent).toContain('Zona/Empresa (hereda)');
      expect(m.el.textContent).toContain(ZONA_A);
      expect(m.el.textContent).not.toContain(`${ZONA_A} (hereda)`);
    });

    it('alta sin elegir zona: el POST no lleva zonaHoraria y se ofrece heredar', async () => {
      const m = await conLista();
      boton(m.el, 'Nueva sucursal')?.click();
      await asentar(m.f);
      expect(valorZona()).toBe('Hereda de la empresa');
      escribir(campoPorEtiqueta(panel(), 'Código'), 'SUR');
      escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Sur');
      await asentar(m.f);
      boton(panel(), 'Crear sucursal')?.click();
      await asentar(m.f);
      expect(m.ctl.expectOne(LISTA).request.body).toEqual({ codigo: 'SUR', nombre: 'Sur' });
    });

    it('AC-SYN-T6-03: alta con zona elegida de la lista del motor', async () => {
      const m = await conLista();
      boton(m.el, 'Nueva sucursal')?.click();
      await asentar(m.f);
      escribir(campoPorEtiqueta(panel(), 'Código'), 'SUR');
      escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Sur');
      await elegir(m, ZONA_A);
      boton(panel(), 'Crear sucursal')?.click();
      await asentar(m.f);
      expect(m.ctl.expectOne(LISTA).request.body).toEqual({
        codigo: 'SUR',
        nombre: 'Sur',
        zonaHoraria: ZONA_A,
      });
    });

    it('AC-SYN-T6-04: editar muestra la zona efectiva; elegir una la manda; volver a heredar manda null', async () => {
      const m = await abrirConZona(CON_ZONA);
      expect(panel().querySelector('[data-zona-efectiva]')?.textContent).toContain('Zona/Empresa');
      expect(valorZona()).toBe('Hereda de la empresa (Zona/Empresa)');
      expect(boton(panel(), 'Guardar cambios')?.disabled).toBe(true);
      await elegir(m, ZONA_B);
      boton(panel(), 'Guardar cambios')?.click();
      await asentar(m.f);
      const q = m.ctl.expectOne(`${LISTA}/s-1`);
      expect(q.request.body).toEqual({ nombre: 'Centro', zonaHoraria: ZONA_B, version: 2 });
      q.flush({ ...CON_ZONA, zonaHoraria: ZONA_B, zonaEfectiva: ZONA_B, version: 3 });
      await asentar(m.f);
      await elegir(m, 'Hereda de la empresa');
      boton(panel(), 'Guardar cambios')?.click();
      await asentar(m.f);
      expect(m.ctl.expectOne(`${LISTA}/s-1`).request.body).toEqual({
        nombre: 'Centro',
        zonaHoraria: null,
        version: 3,
      });
    });

    it('AC-SYN-T6-05: 422 zona_con_operacion se explica junto al campo y la zona anterior se conserva', async () => {
      const m = await abrirConZona({ ...CON_ZONA, zonaHoraria: ZONA_A, zonaEfectiva: ZONA_A });
      await elegir(m, ZONA_B);
      boton(panel(), 'Guardar cambios')?.click();
      await asentar(m.f);
      m.ctl
        .expectOne(`${LISTA}/s-1`)
        .flush(
          { codigo: 'core.sucursal.zona_con_operacion', mensaje: 'interno' },
          { status: 422, statusText: 'x' },
        );
      await asentar(m.f);
      expect(panel().textContent).toContain('la empresa ya tiene operación fechada');
      expect(panel().textContent).not.toContain('interno');
      expect(panel().querySelector('[data-error]')).toBeNull();
      expect(panel().querySelector('[data-zona-efectiva]')?.textContent).toContain(ZONA_A);
    });

    it('AC-SYN-T6-03: zona no IANA (422 core.datos_invalidos con detalle de zonaHoraria) enseña el motivo del servidor y no guarda', async () => {
      const m = await abrirConZona({ ...CON_ZONA, zonaHoraria: ZONA_A, zonaEfectiva: ZONA_A });
      await elegir(m, ZONA_B);
      boton(panel(), 'Guardar cambios')?.click();
      await asentar(m.f);
      m.ctl.expectOne(`${LISTA}/s-1`).flush(
        {
          codigo: 'core.datos_invalidos',
          detalle: [
            {
              campo: 'zonaHoraria',
              mensaje: 'Debe ser un identificador de zona horaria IANA válido.',
            },
          ],
        },
        { status: 422, statusText: 'x' },
      );
      await asentar(m.f);
      expect(panel().textContent).toContain('identificador de zona horaria IANA válido');
      expect(panel().querySelector('[data-zona-efectiva]')?.textContent).toContain(ZONA_A);
    });

    it('respuesta perdida: la repetición del PUT con la misma captura lleva el mismo cuerpo', async () => {
      const m = await abrirConZona(CON_ZONA);
      await elegir(m, ZONA_B);
      boton(panel(), 'Guardar cambios')?.click();
      await asentar(m.f);
      m.ctl.expectOne(`${LISTA}/s-1`).error(new ProgressEvent('error'));
      await asentar(m.f);
      boton(panel(), 'Guardar cambios')?.click();
      await asentar(m.f);
      expect(m.ctl.expectOne(`${LISTA}/s-1`).request.body).toEqual({
        nombre: 'Centro',
        zonaHoraria: ZONA_B,
        version: 2,
      });
    });

    it('una sucursal de baja no deja cambiar la zona', async () => {
      const m = await abrirConZona({ ...BAJ, zonaHoraria: ZONA_A, zonaEfectiva: ZONA_A });
      expect(panel().querySelector('ui-selector [role="combobox"]')?.hasAttribute('disabled')).toBe(
        true,
      );
      expect(boton(panel(), 'Guardar cambios')).toBeFalsy();
      expect(m.f).toBeTruthy();
    });

    it('sin lista del motor, la zona es texto libre y vacío significa heredar', async () => {
      (Intl as unknown as Record<string, unknown>)['supportedValuesOf'] = undefined;
      const m = await abrirConZona({ ...CON_ZONA, zonaHoraria: ZONA_A, zonaEfectiva: ZONA_A });
      const campo = campoPorEtiqueta(panel(), 'Zona horaria (vacío: hereda de la empresa)');
      expect(campo?.value).toBe(ZONA_A);
      escribir(campo, '');
      await asentar(m.f);
      boton(panel(), 'Guardar cambios')?.click();
      await asentar(m.f);
      expect(m.ctl.expectOne(`${LISTA}/s-1`).request.body).toEqual({
        nombre: 'Centro',
        zonaHoraria: null,
        version: 2,
      });
    });

    it('axe sin violaciones con el panel de edición abierto', async () => {
      const m = await abrirConZona(CON_ZONA);
      expect(await violacionesAxe(panel())).toEqual([]);
      expect(m.f).toBeTruthy();
    });
  });

  describe('empresa y organización', () => {
    async function conEmpresa() {
      const m = await conLista();
      document.querySelector<HTMLElement>('[role="tab"]:not([aria-selected="true"])')?.click();
      await asentar(m.f);
      m.ctl
        .expectOne(`${API}/core/empresas`)
        .flush({ datos: [EMPRESA], pagina: 1, tamano: 50, total: 1 });
      m.ctl
        .expectOne(`${API}/core/organizacion`)
        .flush({ id: 'o-1', nombre: 'Grupo de Prueba', activo: true, version: 1 });
      await asentar(m.f);
      return m;
    }

    it('muestra la empresa propia y la organización (solo consulta, sin controles de edición para ella)', async () => {
      const m = await conEmpresa();
      expect(campoPorEtiqueta(m.el, 'Razón social')?.value).toBe('Empresa de Prueba SA');
      expect(m.el.querySelector('[data-organizacion]')?.textContent).toContain('Grupo de Prueba');
      expect(m.el.querySelector('[data-organizacion] input')).toBeNull();
    });

    it('guardar manda PUT /empresas/{id} con todos los datos y la versión; después usa la nueva', async () => {
      const m = await conEmpresa();
      expect(boton(m.el, 'Guardar empresa')?.disabled).toBe(true);
      escribir(campoPorEtiqueta(m.el, 'Razón social'), 'Empresa de Prueba SA de CV');
      await asentar(m.f);
      boton(m.el, 'Guardar empresa')?.click();
      await asentar(m.f);
      const q = m.ctl.expectOne(`${API}/core/empresas/e-1`);
      expect(q.request.method).toBe('PUT');
      expect(q.request.body).toEqual({
        razonSocial: 'Empresa de Prueba SA de CV',
        identificadorFiscal: 'XAXX010101000',
        moneda: 'MXN',
        zonaHoraria: 'America/Mexico_City',
        preciosConImpuesto: true,
        version: 6,
      });
      q.flush({ ...EMPRESA, razonSocial: 'Empresa de Prueba SA de CV', version: 7 });
      await asentar(m.f);
      escribir(campoPorEtiqueta(m.el, 'Moneda'), 'USD');
      await asentar(m.f);
      boton(m.el, 'Guardar empresa')?.click();
      await asentar(m.f);
      expect(m.ctl.expectOne(`${API}/core/empresas/e-1`).request.body.version).toBe(7);
    });

    it('criterio 5: 409 de versión ofrece recargar y recargar solo lee', async () => {
      const m = await conEmpresa();
      escribir(campoPorEtiqueta(m.el, 'Moneda'), 'USD');
      await asentar(m.f);
      boton(m.el, 'Guardar empresa')?.click();
      await asentar(m.f);
      m.ctl
        .expectOne(`${API}/core/empresas/e-1`)
        .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
      await asentar(m.f);
      m.ctl.expectNone((r) => r.method === 'PUT');
      boton(m.el, 'Recargar')?.click();
      await asentar(m.f);
      expect(m.ctl.expectOne(`${API}/core/empresas`).request.method).toBe('GET');
      m.ctl.expectOne(`${API}/core/organizacion`);
    });

    it('422 de identificador fiscal repetido se explica', async () => {
      const m = await conEmpresa();
      escribir(campoPorEtiqueta(m.el, 'Identificador fiscal'), 'OTRO');
      await asentar(m.f);
      boton(m.el, 'Guardar empresa')?.click();
      await asentar(m.f);
      m.ctl
        .expectOne(`${API}/core/empresas/e-1`)
        .flush(
          { codigo: 'core.empresa.identificador_fiscal_repetido' },
          { status: 422, statusText: 'x' },
        );
      await asentar(m.f);
      expect(m.el.querySelector('[data-error]')?.textContent).toContain('identificador fiscal');
    });

    it('axe sin violaciones en la pestaña de empresa', async () => {
      const m = await conEmpresa();
      expect(await violacionesAxe(m.el)).toEqual([]);
    });
  });

  it('criterio 7: axe sin violaciones en la lista, el panel y la confirmación reforzada; Alt+N abre el alta', async () => {
    const m = await conLista();
    expect(await violacionesAxe(m.el)).toEqual([]);
    boton(m.el, 'Abrir la sucursal CEN')?.click();
    await asentar(m.f);
    expect(await violacionesAxe(panel())).toEqual([]);
    accion('baja').click();
    await asentar(m.f);
    expect(await violacionesAxe(dialogo())).toEqual([]);
    boton(dialogo(), 'Cancelar')?.click();
    await asentar(m.f);
    document.querySelector<HTMLElement>('.ui-panel-lateral [aria-label="Cerrar"]')?.click();
    await asentar(m.f);
    document.dispatchEvent(
      new KeyboardEvent('keydown', { key: 'n', altKey: true, bubbles: true, cancelable: true }),
    );
    await asentar(m.f);
    expect(panel()?.textContent).toContain('Crear sucursal');
  });

  it('IT-514: el tamaño de página sale del interruptor «Ver 50 filas»: ajustado pide lo que cabe, encendido 50', async () => {
    const m = await conLista();
    const el = m.f.nativeElement as HTMLElement;
    expect(el.querySelector('ui-interruptor-filas [data-ver-50]')).not.toBeNull();
    TestBed.inject(FilasServicio).ver50.set(false); // diseño 2026-12: encendido por omisión
    TestBed.inject(FilasServicio).ajustarA(38 + 13 * 36);
    m.f.detectChanges();
    m.ctl
      .expectOne(`${LISTA}?pagina=1&tamano=13`)
      .flush({ datos: [], pagina: 1, tamano: 50, total: 0 });
    await asentar(m.f);
    (el.querySelector('[data-ver-50]') as HTMLInputElement).click();
    m.f.detectChanges();
    m.ctl
      .expectOne(`${LISTA}?pagina=1&tamano=50`)
      .flush({ datos: [], pagina: 1, tamano: 50, total: 0 });
    await asentar(m.f);
  });
});
