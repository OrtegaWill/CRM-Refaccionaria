import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { OrganizacionServicio } from './organizacion.servicio';
import { interceptorDelPortal } from './portal.interceptor';
import { SesionDelPortal } from './sesion-del-portal';

const P = '/api/v1/portal';
const tic = () => new Promise((r) => setTimeout(r));

describe('Portal: empresas, sucursales, enlace e invitación (IT-644; SPEC-SYN-003 §6 y §7.1)', () => {
  function montar() {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([interceptorDelPortal])),
        provideHttpClientTesting(),
      ],
    });
    const sesion = TestBed.inject(SesionDelPortal);
    sesion.entro('marca-uno');
    sesion.completo('marca-dos');
    return {
      org: TestBed.inject(OrganizacionServicio),
      sesion,
      ctl: TestBed.inject(HttpTestingController),
    };
  }

  it('IT-651: el estado de las sucursales es una lectura sin marca que entrega los elementos', async () => {
    const c = montar();
    const respuesta = c.org.estadosDeSucursales();
    const p = c.ctl.expectOne(`${P}/sucursales/estado`);
    expect(p.request.method).toBe('GET');
    expect(p.request.headers.has('X-Marca-Portal')).toBe(false);
    p.flush({ elementos: [{ sucursalId: 's-1', nombre: 'Centro', estado: 'alDia' }] });
    expect(await respuesta).toEqual({
      ok: true,
      valor: [{ sucursalId: 's-1', nombre: 'Centro', estado: 'alDia' }],
    });
  });

  it('cuerpos exactos de cada escritura, con la marca; las lecturas sin marca', async () => {
    const c = montar();
    const datos = {
      razonSocial: 'Empresa Ficticia SA',
      identificadorFiscal: 'XAXX010101000',
      moneda: 'MXN',
      zonaHoraria: 'America/Mexico_City',
      preciosConImpuesto: true,
    };
    void c.org.empresas();
    const lista = c.ctl.expectOne(`${P}/empresas`);
    expect(lista.request.method).toBe('GET');
    expect(lista.request.headers.has('X-Marca-Portal')).toBe(false);
    lista.flush({ elementos: [] });

    void c.org.crearEmpresa(datos);
    const crear = c.ctl.expectOne({ method: 'POST', url: `${P}/empresas` });
    expect(crear.request.body).toEqual({
      razonSocial: 'Empresa Ficticia SA',
      identificadorFiscal: 'XAXX010101000',
      moneda: 'MXN',
      zonaHoraria: 'America/Mexico_City',
      preciosConImpuesto: true,
    });
    expect(crear.request.headers.get('X-Marca-Portal')).toBe('marca-dos');

    void c.org.editarEmpresa('e-1', 7, datos);
    const editar = c.ctl.expectOne({ method: 'PUT', url: `${P}/empresas/e-1` });
    expect(editar.request.body).toEqual({
      razonSocial: 'Empresa Ficticia SA',
      identificadorFiscal: 'XAXX010101000',
      moneda: 'MXN',
      zonaHoraria: 'America/Mexico_City',
      preciosConImpuesto: true,
      version: 7,
    });

    void c.org.sucursales('e-1');
    expect(c.ctl.expectOne(`${P}/sucursales?empresaId=e-1`).request.method).toBe('GET');
    void c.org.sucursales();
    expect(c.ctl.expectOne(`${P}/sucursales`).request.params.keys()).toEqual([]);

    void c.org.crearSucursal({
      empresaId: 'e-1',
      codigo: 'S01',
      nombre: 'Centro',
      zonaHoraria: null,
    });
    expect(c.ctl.expectOne({ method: 'POST', url: `${P}/sucursales` }).request.body).toEqual({
      empresaId: 'e-1',
      codigo: 'S01',
      nombre: 'Centro',
      zonaHoraria: null,
    });
    void c.org.editarSucursal('s-1', 3, { nombre: 'Norte', zonaHoraria: 'America/Monterrey' });
    expect(c.ctl.expectOne({ method: 'PUT', url: `${P}/sucursales/s-1` }).request.body).toEqual({
      nombre: 'Norte',
      zonaHoraria: 'America/Monterrey',
      version: 3,
    });

    void c.org.codigoDeEnlace('s-1', 'adoptar');
    expect(c.ctl.expectOne(`${P}/sucursales/s-1/codigo-enlace`).request.body).toEqual({
      modo: 'adoptar',
    });
    void c.org.suspenderEnlace('s-1');
    expect(c.ctl.expectOne(`${P}/sucursales/s-1/suspender-enlace`).request.method).toBe('POST');
    void c.org.revocarEnlace('s-1');
    expect(c.ctl.expectOne(`${P}/sucursales/s-1/revocar-enlace`).request.method).toBe('POST');
    void c.org.invitar('admin@ejemplo.test');
    expect(c.ctl.expectOne(`${P}/invitaciones`).request.body).toEqual({
      correo: 'admin@ejemplo.test',
    });
  });

  it('403, 404, 409 y 422: texto propio o del servidor, y campos del detalle', async () => {
    const c = montar();
    const casos: [number, object, string, Record<string, string> | undefined][] = [
      [
        403,
        { codigo: 'core.permiso.denegado', mensaje: 'x' },
        'No tiene permiso para esta acción. Pídalo al administrador.',
        undefined,
      ],
      [
        404,
        { codigo: 'core.no_existe', mensaje: 'x' },
        'Ya no existe o no está a su alcance. Actualice la lista.',
        undefined,
      ],
      [
        409,
        { codigo: 'core.version_obsoleta', mensaje: 'x' },
        'Otra persona cambió esto mientras usted lo editaba. Se cargó la versión nueva; sus datos siguen escritos: revíselos y guarde otra vez.',
        undefined,
      ],
      [
        422,
        {
          codigo: 'core.datos_invalidos',
          mensaje: 'Datos no válidos del servidor.',
          detalle: [{ campo: 'moneda', mensaje: 'Debe ser un código ISO 4217 de tres letras.' }],
        },
        'Datos no válidos del servidor.',
        { moneda: 'Debe ser un código ISO 4217 de tres letras.' },
      ],
    ];
    for (const [estado, cuerpo, mensaje, campos] of casos) {
      const r = c.org.empresas();
      c.ctl.expectOne(`${P}/empresas`).flush(cuerpo, { status: estado, statusText: 'x' });
      const v = await r;
      expect(v.ok).toBe(false);
      if (!v.ok) {
        expect(v.error.estado).toBe(estado);
        expect(v.error.mensaje).toBe(mensaje);
        expect(v.error.campos).toEqual(campos);
      }
    }
  });

  it('mutación 5: revocar con el segundo factor cancelado no se reintenta ni se da por hecho', async () => {
    const c = montar();
    const r = c.org.revocarEnlace('s-1');
    c.ctl
      .expectOne(`${P}/sucursales/s-1/revocar-enlace`)
      .flush({ codigo: 'portal.sesion.confirmar' }, { status: 403, statusText: 'Forbidden' });
    await tic();
    expect(c.sesion.confirmando()).toBe(true);
    c.sesion.cancelarConfirmacion();
    const v = await r;
    expect(v.ok).toBe(false);
    if (!v.ok) expect(v.error.codigo).toBe('portal.sesion.confirmar');
    c.ctl.expectNone(`${P}/sucursales/s-1/revocar-enlace`);
    c.ctl.verify();
  });
});
