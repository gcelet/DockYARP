# YARP dynamic configuration delta

## ADDED Requirements

### Requirement: Global request body-size limit
The system SHALL apply the limit `Proxy:MaxRequestBodySize` (in bytes, default 30,000,000) to a request whose route
defines no limit of its own. A route's own limit SHALL win, whether higher or lower. In both places `0` SHALL mean
unlimited. A negative global limit SHALL stop the application at startup.

#### Scenario: The global limit applies to a route without one
- **WHEN** `Proxy__MaxRequestBodySize=50000000` is set and a request matches a route with no limit of its own
- **THEN** the request's maximum body size is 50,000,000 bytes

#### Scenario: The default global limit
- **WHEN** neither the route nor the configuration defines a limit
- **THEN** the request's maximum body size is 30,000,000 bytes

#### Scenario: The route's limit wins over the global one
- **WHEN** the global limit is 1,000 bytes and a route defines 5,000, or the other way round
- **THEN** the route's own value applies

#### Scenario: Unlimited uploads
- **WHEN** the effective limit is `0` and a client uploads more than 30,000,000 bytes
- **THEN** the whole body reaches the backend

#### Scenario: A negative global limit
- **WHEN** `Proxy__MaxRequestBodySize=-1` is set
- **THEN** the application fails to start with an error naming the key

### Requirement: Body-size refusal warning
When the system rejects a request because its body exceeds the effective limit, it SHALL log one warning naming the
route's host, the limit, and the setting the limit comes from, plus the declared size when there is one.

#### Scenario: Declared oversized body
- **WHEN** a request declares a `Content-Length` above the effective limit
- **THEN** one warning names the host, the limit, its source, and the declared size, without a stack trace

#### Scenario: Undeclared oversized body
- **WHEN** a body sent without a `Content-Length` exceeds the effective limit
- **THEN** one warning names the host, the limit, and its source

#### Scenario: A backend's own 413
- **WHEN** a request within the limit is proxied and the backend itself answers 413
- **THEN** the response is passed through and no body-size warning is logged

## MODIFIED Requirements

### Requirement: Per-route request body-size limit
The system SHALL apply the effective body-size limit (the route's own, else the global one) to every request that
matches a route, before it is proxied. When the request declares a `Content-Length` that exceeds the limit, the
system SHALL reject it with 413 **before proxying** (without opening a backend connection); an over-limit body sent
without a declared `Content-Length` SHALL still be rejected during the read.

#### Scenario: Body-size limit is applied
- **WHEN** a request matches a route with a maximum request body size
- **THEN** the request's maximum body size is set to that limit before proxying

#### Scenario: No limit leaves the request unchanged
- **WHEN** a request matches no route, so it has no effective limit
- **THEN** the request's maximum body size is left unchanged

#### Scenario: Declared oversized body is rejected before proxying
- **WHEN** a request declares a `Content-Length` above the effective limit
- **THEN** the response status is 413 and the request is not proxied to a backend

#### Scenario: Undeclared oversized body is rejected during the read
- **WHEN** a request exceeds the effective limit but declares no `Content-Length`
- **THEN** the request is still rejected with 413
