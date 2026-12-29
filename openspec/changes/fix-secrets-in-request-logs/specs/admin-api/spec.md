# Admin API delta

## ADDED Requirements

### Requirement: No query-string credentials in the default logs
With the shipped logging configuration, the system SHALL NOT write a request's query string to any log, whether the
request is proxied, fails to reach its backend, or is answered by DockYarp itself. Forwarding errors SHALL still be
logged.

#### Scenario: A proxied request with an API key
- **WHEN** a request with `?apikey=secret` is proxied with the default configuration
- **THEN** `secret` appears in no log line

#### Scenario: The backend cannot be reached
- **WHEN** a request with `?apikey=secret` is routed to a backend that refuses the connection
- **THEN** the forwarding error is logged and `secret` appears in no log line

#### Scenario: The default level is made more verbose
- **WHEN** the operator sets `Logging__LogLevel__Default=Debug` and a request with `?apikey=secret` is proxied
- **THEN** `secret` appears in no log line

### Requirement: Access-log query masking
In the access log's `Query` and `Referer` fields, the system SHALL replace the value of each sensitive query
parameter with `***` and SHALL keep its name and every other parameter unchanged. A parameter SHALL be sensitive when
its percent-decoded name equals, ignoring case, a built-in credential name or a name configured in
`AccessLog:MaskedQueryParameters`. Configured names SHALL add to the built-in ones.

#### Scenario: A built-in name is masked in the query
- **WHEN** `AccessLog:Fields` includes `Query` and a request has `?page=2&ApiKey=secret&sort=asc`
- **THEN** the field is `?page=2&ApiKey=***&sort=asc`

#### Scenario: The referrer is masked
- **WHEN** `AccessLog:Fields` includes `Referer` and the header is `https://app.example.com/a?access_token=secret&b=1`
- **THEN** the field is `https://app.example.com/a?access_token=***&b=1`

#### Scenario: An encoded name is masked
- **WHEN** `AccessLog:Fields` includes `Query` and a request has `?%61pikey=secret`
- **THEN** the field is `?%61pikey=***`

#### Scenario: A name that only contains a built-in name is kept
- **WHEN** `AccessLog:Fields` includes `Query` and a request has `?tokenizer=bert`
- **THEN** the field is `?tokenizer=bert`

#### Scenario: A configured name is added to the built-in ones
- **WHEN** the operator sets `AccessLog__MaskedQueryParameters__0=code` and a request has `?code=abc&token=def`
- **THEN** the `Query` field is `?code=***&token=***`

## MODIFIED Requirements

### Requirement: Access-log control-character escaping
Every request-derived value written to the access log SHALL have its control characters (Unicode category `Cc`)
replaced by a `\xNN` escape, in the default entry and in every selectable field, so one request always yields one
log line and cannot inject terminal control sequences.

#### Scenario: An encoded newline in the path is escaped
- **WHEN** a client requests `/a%0Ab` and Kestrel decodes the path to `/a` + LF + `b`
- **THEN** the logged path is `/a\x0Ab` and the entry is a single line

#### Scenario: Other control characters are escaped
- **WHEN** a request-derived value contains a carriage return or an escape character (`%0D`, `%1B`)
- **THEN** they are logged as `\x0D` and `\x1B`

#### Scenario: Ordinary values are unchanged
- **WHEN** a request-derived value contains no control character and no sensitive query parameter
- **THEN** it is logged exactly as received
