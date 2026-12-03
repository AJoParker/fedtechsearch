// CloudFront Function on the S3 (default) behavior only.
// - www.<domain> redirects to the apex.
// - Paths without a file extension (/stats, /alerts, /privacy) are Angular routes: serve
//   /index.html. Done here instead of distribution-wide custom error pages, which would also turn
//   the API's 404 and 410 into 200.
function handler(event) {
  var request = event.request;
  var host = request.headers.host ? request.headers.host.value : '';

  if (host.indexOf('www.') === 0) {
    var query = [];
    for (var key in request.querystring) {
      var item = request.querystring[key];
      var values = item.multiValue ? item.multiValue : [item];
      for (var i = 0; i < values.length; i++) {
        query.push(key + (values[i].value ? '=' + values[i].value : ''));
      }
    }
    return {
      statusCode: 301,
      statusDescription: 'Moved Permanently',
      headers: {
        location: { value: 'https://' + host.substring(4) + request.uri + (query.length ? '?' + query.join('&') : '') }
      }
    };
  }

  var last = request.uri.substring(request.uri.lastIndexOf('/') + 1);
  if (last.indexOf('.') === -1) {
    request.uri = '/index.html';
  }
  return request;
}
