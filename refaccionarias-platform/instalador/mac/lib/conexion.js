// Conexión HTTPS de autorizar-equipo.sh en la Mac (IT-861; DEC-316, ADR-018; enmienda de SPEC-SYN-001 §6.1).
// Se corre con: osascript -l JavaScript conexion.js <orden> ...   (viene con macOS; no hace falta instalar nada).
//   confiable <direccion>                         ¿la Mac confía ya en el servidor? Imprime CONFIABLE o NO_CONFIABLE.
//   activar <direccion> <etiqueta> <archivo-json> POST /api/v1/syn/activacion/equipo presentando la identidad del
//                                                 Secure Enclave con esa etiqueta. Imprime ESTADO <código HTTP> (0 = sin respuesta).
// Por qué así: el curl de macOS no encuentra las identidades del Secure Enclave y los bloques de NSURLSession no se pueden
// llamar desde JavaScript; NSURLConnection sí deja presentar la identidad desde su delegado.
// La confianza en el servidor es SIEMPRE la del sistema (performDefaultHandling): nunca se acepta un servidor no confiable.
// No imprime el cuerpo de la petición (lleva el código) ni guarda nada en disco.
ObjC.import('Foundation');
ObjC.import('Security');

function Clase(nombre) { return $.NSClassFromString(nombre); }
function Objeto(ref) { try { return ObjC.castRefToObject(ref); } catch (e) { return ref; } }
function Si() { return $.NSNumber.numberWithBool(true); }

// La identidad (certificado + llave) del Secure Enclave con esa etiqueta. Exige que haya exactamente una.
function Identidad(etiqueta) {
  var q = $.NSMutableDictionary.alloc.init;
  q.setObjectForKey(Objeto($.kSecClassIdentity), Objeto($.kSecClass));
  q.setObjectForKey($(etiqueta), Objeto($.kSecAttrLabel));
  q.setObjectForKey(Si(), Objeto($.kSecReturnRef));
  q.setObjectForKey(Si(), Objeto($.kSecReturnAttributes));
  q.setObjectForKey(Objeto($.kSecMatchLimitAll), Objeto($.kSecMatchLimit));
  q.setObjectForKey(Si(), Objeto($.kSecUseDataProtectionKeychain));
  var r = Ref();
  if ($.SecItemCopyMatching(q, r) != 0) return null;
  var lista = Objeto(r[0]);
  if (lista.count != 1) return null;
  return lista.objectAtIndex(0).objectForKey(Objeto($.kSecValueRef));
}

var siguiente = 0;
// Hace la petición y espera la respuesta (15 s como máximo). identidad puede ser null.
function Pedir(peticion, identidad) {
  var e = { fin: false, estado: 0 };
  var nombre = 'DelegadoAutorizarEquipo' + (siguiente++);
  ObjC.registerSubclass({ name: nombre, superclass: 'NSObject', methods: {
    'connection:willSendRequestForAuthenticationChallenge:': { types: ['void', ['id', 'id']], implementation: function (c, reto) {
      var metodo = reto.protectionSpace.authenticationMethod.js;
      if (metodo == 'NSURLAuthenticationMethodClientCertificate' && identidad) {
        reto.sender.useCredentialForAuthenticationChallenge(
          Clase('NSURLCredential').credentialWithIdentityCertificatesPersistence(identidad, $(), 1), reto);
      } else {
        reto.sender.performDefaultHandlingForAuthenticationChallenge(reto);
      }
    } },
    'connection:didReceiveResponse:': { types: ['void', ['id', 'id']], implementation: function (c, resp) { e.estado = resp.statusCode; } },
    'connectionDidFinishLoading:': { types: ['void', ['id']], implementation: function (c) { e.fin = true; } },
    'connection:didFailWithError:': { types: ['void', ['id', 'id']], implementation: function (c, err) { e.fin = true; } } } });
  var conexion = Clase('NSURLConnection').alloc.initWithRequestDelegateStartImmediately(peticion, Clase(nombre).alloc.init, false);
  conexion.start;
  var limite = $.NSDate.dateWithTimeIntervalSinceNow(15);
  while (!e.fin && $.NSDate.date.compare(limite) < 0) $.NSRunLoop.currentRunLoop.runUntilDate($.NSDate.dateWithTimeIntervalSinceNow(0.05));
  if (!e.fin) conexion.cancel;
  return e.estado;
}

function Peticion(direccion, ruta) {
  var p = Clase('NSMutableURLRequest').requestWithURL(Clase('NSURL').URLWithString($(direccion + ruta)));
  p.setTimeoutInterval(15);
  return p;
}

function run(argv) {
  var orden = argv[0];
  if (orden == 'confiable' && argv.length == 2) {
    // Cualquier respuesta HTTP (aunque sea 4xx) prueba que el TLS se estableció con la confianza del sistema.
    return Pedir(Peticion(argv[1], '/'), null) > 0 ? 'CONFIABLE' : 'NO_CONFIABLE';
  }
  if (orden == 'activar' && argv.length == 4) {
    var identidad = Identidad(argv[2]);
    if (!identidad) return 'ESTADO 0 SIN_IDENTIDAD';
    var cuerpo = Clase('NSData').dataWithContentsOfFile($(argv[3]));
    if (cuerpo.isNil()) return 'ESTADO 0 SIN_CUERPO';
    var p = Peticion(argv[1], '/api/v1/syn/activacion/equipo');
    p.setHTTPMethod($('POST'));
    p.setValueForHTTPHeaderField($('application/json'), $('Content-Type'));
    p.setValueForHTTPHeaderField(Clase("NSUUID").UUID.UUIDString, $('Idempotency-Key'));
    p.setHTTPBody(cuerpo);
    return 'ESTADO ' + Pedir(p, identidad);
  }
  return 'USO: confiable <direccion> | activar <direccion> <etiqueta> <archivo-json>';
}
