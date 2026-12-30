# Construction guides

`Events.cs` carries the client's guide-cache generation in the request and response. The server echoes
it unchanged. This lets the client discard a reply sent before a recipe or graph reload without assuming
that the two hosts reload prototypes at the same time.
