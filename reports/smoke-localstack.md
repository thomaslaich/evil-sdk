# Smoke test report

Target `localstack` at `http://localhost:4566/`, 16/16 passed, 0 failed.

| Service | Test | Operation | Expect | Result | Seconds | Detail |
| --- | --- | --- | --- | --- | --- | --- |
| CloudwatchLogs | DescribeLogGroupsSuccess | DescribeLogGroups | success | pass | 0.9 |  |
| CloudwatchLogs | GetLogEventsFailure | GetLogEvents | failure | pass | 0.1 | ResourceNotFoundException: The specified log group does not exist. |
| Dynamodb | ListTablesSuccess | ListTables | success | pass | 2.3 |  |
| Eventbridge | DescribeRuleFailure | DescribeRule | failure | pass | 0.4 | ResourceNotFoundException: Rule fake-rule does not exist on EventBus default. |
| Eventbridge | ListRulesSuccess | ListRules | success | pass | 0.1 |  |
| Iam | GetUserFailure | GetUser | failure | pass | 0.4 | NoSuchEntityException: The user with name fake_user cannot be found. |
| Iam | ListUsersSuccess | ListUsers | success | pass | 0.0 |  |
| Kinesis | DescribeStreamFailure | DescribeStream | failure | pass | 1.9 | ResourceNotFoundException: Stream arn arn:aws:kinesis:us-west-2:<account-id>:stream/bogus-stream-name not found |
| Kinesis | ListStreamsSuccess | ListStreams | success | pass | 0.1 |  |
| Lambda | ErrorInvalidFunctionName | Invoke | failure: ResourceNotFoundException | pass | 0.5 | ResourceNotFoundException: Function not found: arn:aws:lambda:us-west-2:<account-id>:function:bogus-function:$LATEST |
| Lambda | ListFunctionsSuccess | ListFunctions | success | pass | 0.0 |  |
| Route53 | GetHostedZoneFailure | GetHostedZone | failure | pass | 0.3 | NoSuchHostedZone: No hosted zone found with ID: fake-zone |
| Route53 | ListHostedZonesSuccess | ListHostedZones | success | pass | 0.0 |  |
| SecretsManager | DescribeSecretFailure | DescribeSecret | failure | pass | 0.2 | ResourceNotFoundException: Secrets Manager can't find the specified secret. |
| SecretsManager | ListSecretsSuccess | ListSecrets | success | pass | 0.1 |  |
| Sns | ListTopicsSuccess | ListTopics | success | pass | 0.3 |  |
